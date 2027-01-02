using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Dormancy;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using static System.FormattableString;

namespace Content.Server._WG.PerfProbe;

/// <summary>What the ticks of one window took with the setting on or off, and the average load meanwhile.</summary>
public sealed record WGPerfWindow(bool On, WGPerfTicks Ticks, double Alive, double Entities, double Npcs);

/// <summary>
/// What turning the setting on does to the average tick and its p95, in milliseconds: the mean over the pairs of
/// neighbouring windows compared, the average's change in each of them, and how many pairs were left out.
/// </summary>
public sealed record WGPerfVerdict(double Avg, double P95, double[] Pairs, int LeftOut);

/// <summary>
/// Measures what a server setting does to the tick of a running server: turns it on and off by turns and compares each
/// window with the next. The setting goes back to what it was at the end.
/// </summary>
public sealed partial class WGPerfCompareSystem : EntitySystem
{
    /// <summary>Windows that differ by more people alive than this aren't compared.</summary>
    private const double PeopleApart = 5;

    /// <summary>Nor are windows whose entities differ by more than this share.</summary>
    private const double EntitiesApart = 0.03;

    /// <summary>In minutes.</summary>
    private const float LongestWindow = 120f;

    /// <summary>The ticks right after a change don't count.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);

    /// <summary>How often the load is looked at.</summary>
    private static readonly TimeSpan SampleEvery = TimeSpan.FromSeconds(5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGTickWatchSystem _tickWatch = default!;

    private readonly List<WGPerfWindow> _windows = new();
    private readonly List<string> _lines = new();
    private Run? _run;

    public bool Running => _run != null;

    /// <summary>The finished windows of the running comparison, or of the last one.</summary>
    public IReadOnlyList<WGPerfWindow> Windows => _windows;

    /// <summary>What the running comparison, or the last one, has written to the log.</summary>
    public IReadOnlyList<string> Lines => _lines;

    private sealed class Run(string setting, TimeSpan length, int windows, bool was)
    {
        public readonly string Setting = setting;
        public readonly TimeSpan Length = length;
        public readonly int Windows = windows;

        /// <summary>What the setting goes back to.</summary>
        public readonly bool Was = was;

        public readonly WGPerfClock Clock = new();
        public bool On;
        public TimeSpan From;
        public TimeSpan NextSample;
        public int Samples;
        public double Alive;
        public double Entities;
        public double Npcs;
    }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGTickWatchSystem));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Stop("the round ended"));
    }

    /// <summary>Whether this is an on/off setting that clients don't have.</summary>
    public bool CanCompare(string setting)
    {
        return _cfg.IsCVarRegistered(setting)
               && _cfg.GetCVarType(setting) == typeof(bool)
               && (_cfg.GetCVarFlags(setting) & CVar.SERVERONLY) != 0;
    }

    /// <summary>Starts a comparison of so many windows, each of this many minutes, beginning with the setting as it is.</summary>
    public bool TryStart(string setting, float minutes, int windows, [NotNullWhen(false)] out string? problem)
    {
        problem = null;
        if (_run != null)
            problem = Loc.GetString("wg-perf-compare-running", ("setting", _run.Setting));
        else if (!CanCompare(setting))
            problem = Loc.GetString("wg-perf-compare-setting", ("setting", setting));
        else if (minutes is not (> 0f and <= LongestWindow) || windows < 2)
            problem = Loc.GetString("wg-perf-compare-length", ("longest", LongestWindow));

        if (problem != null)
            return false;

        _windows.Clear();
        _lines.Clear();
        var was = _cfg.GetCVar<bool>(setting);
        _run = new Run(setting, TimeSpan.FromMinutes(minutes), windows, was);
        Report(Invariant($"Comparing {setting}: {windows} windows of {minutes} min, {Word(was)} in the first."));
        Begin(_run, was);
        return true;
    }

    /// <summary>Ends the comparison, puts the setting back and reports what was measured. False when none was running.</summary>
    public bool Stop(string why)
    {
        if (_run is not { } run)
            return false;

        _run = null;
        _cfg.SetCVar(run.Setting, run.Was);
        Report($"Comparison of {run.Setting} over: {why}. It is {Word(run.Was)} again.");
        ReportVerdict(run);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_run is not { } run)
            return;

        if (_cfg.GetCVar<bool>(run.Setting) != run.On)
        {
            _run = null;
            Report($"Comparison of {run.Setting} over: someone else turned it {Word(!run.On)}, and it stays that way.");
            ReportVerdict(run);
            return;
        }

        var now = _timing.CurTime;
        if (now < run.From)
            return;

        var latest = _tickWatch.Latest;
        if (latest.Tick == _timing.CurTick)
            run.Clock.Tick(latest.Ms, _timing.TickPeriod.TotalMilliseconds);

        if (now >= run.NextSample)
            Sample(run, now);

        if (now >= run.From + run.Length)
            Finish(run);
    }

    private void Begin(Run run, bool on)
    {
        run.On = on;
        run.From = _timing.CurTime + Settle;
        run.NextSample = run.From;
        run.Samples = 0;
        run.Alive = run.Entities = run.Npcs = 0;
        _cfg.SetCVar(run.Setting, on);
    }

    private void Sample(Run run, TimeSpan now)
    {
        run.NextSample = now + SampleEvery;
        run.Samples++;
        run.Alive += CountAlive();
        run.Entities += EntityManager.EntityCount;
        run.Npcs += Count<ActiveNPCComponent>();
    }

    /// <summary>People in a body that isn't dead. Those in the queue, the lobby or a ghost cost the tick next to nothing.</summary>
    private int CountAlive()
    {
        var alive = 0;
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame
                && session.AttachedEntity is { } body
                && TryComp<MobStateComponent>(body, out var mob)
                && !_mobState.IsDead(body, mob))
                alive++;
        }

        return alive;
    }

    private void Finish(Run run)
    {
        if (run.Clock.Close() is not { } ticks)
        {
            Stop("no tick was timed");
            return;
        }

        var window = new WGPerfWindow(run.On, ticks, run.Alive / run.Samples, run.Entities / run.Samples, run.Npcs / run.Samples);
        _windows.Add(window);
        Report(Invariant($"Window {_windows.Count} of {run.Windows}, {run.Setting} {Word(window.On)}: ")
               + Invariant($"average {ticks.Avg:F2} ms, p95 {ticks.P95:F2}, {100.0 * ticks.Over / ticks.Measured:F1}% of {ticks.Measured} ticks over budget; ")
               + Invariant($"{window.Alive:F0} alive, {window.Entities:F0} entities, {window.Npcs:F0} NPCs awake."));

        if (_windows.Count < run.Windows)
            Begin(run, !run.On);
        else
            Stop("every window is done");
    }

    private void ReportVerdict(Run run)
    {
        if (_windows.Count < 2)
            return;

        var verdict = Judge(_windows);
        if (verdict.Pairs.Length == 0)
        {
            Report("No two neighbouring windows had about the same load, so there is nothing to compare.");
            return;
        }

        var pairs = string.Join(", ", verdict.Pairs.Select(change => Invariant($"{change:+0.00;-0.00}")));
        Report(Invariant($"{run.Setting} on against off: average {verdict.Avg:+0.00;-0.00} ms, p95 {verdict.P95:+0.00;-0.00} ms. ")
               + Invariant($"Average by pair of neighbouring windows: {pairs}. Left out for unequal load: {verdict.LeftOut}."));
    }

    /// <summary>
    /// Compares each window with the next. On comes first in one pair and off in the next, so a world that grows weighs on
    /// both alike.
    /// </summary>
    public static WGPerfVerdict Judge(IReadOnlyList<WGPerfWindow> windows)
    {
        var averages = new List<double>();
        var p95s = new List<double>();
        var leftOut = 0;
        for (var i = 1; i < windows.Count; i++)
        {
            var (on, off) = windows[i].On ? (windows[i], windows[i - 1]) : (windows[i - 1], windows[i]);
            if (Math.Abs(on.Alive - off.Alive) > PeopleApart
                || Math.Abs(on.Entities - off.Entities) > EntitiesApart * Math.Max(on.Entities, off.Entities))
            {
                leftOut++;
                continue;
            }

            averages.Add(on.Ticks.Avg - off.Ticks.Avg);
            p95s.Add(on.Ticks.P95 - off.Ticks.P95);
        }

        return new WGPerfVerdict(
            averages.Count > 0 ? averages.Average() : 0,
            p95s.Count > 0 ? p95s.Average() : 0,
            averages.ToArray(),
            leftOut);
    }

    private static string Word(bool on) => on ? "on" : "off";

    private void Report(string line)
    {
        _lines.Add(line);
        Log.Info(line);
    }
}
