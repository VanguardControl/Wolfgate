using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Blueprints;

/// <summary>Where a server's research points come from.</summary>
public enum WGPointSource : byte
{
    Farm,
    Anomaly,
    Artifact,
    Disk,
    Bounty,
    Heart,
}

/// <summary>
/// Counts what a round's science comes to and writes it to the log when the round ends: points by source, technology bought
/// and hunted, and how each hunt ended. The prices and limits are set from these lines.
/// </summary>
public sealed partial class WGBlueprintTallySystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    /// <summary>What a ship should have bought within a while of getting its server.</summary>
    private const string FirstGoal = "AdvancedParts";
    private static readonly TimeSpan FirstGoalTime = TimeSpan.FromMinutes(45);

    /// <summary>From when a ship's server counts as a late one, and what it should have bought within a while.</summary>
    private static readonly TimeSpan LateFrom = TimeSpan.FromMinutes(90);
    private static readonly TimeSpan LateGoalTime = TimeSpan.FromMinutes(30);
    private const int LateGoal = 3;

    private readonly Dictionary<WGPointSource, long> _points = new();
    private readonly Dictionary<string, (int Count, long Points)> _bought = new();
    private readonly Dictionary<string, int> _unlocked = new();
    private readonly Dictionary<int, int> _hunts = new();
    private readonly Dictionary<WGBlueprintHuntEnd, int> _ends = new();
    /// <summary>By the ship or station the server stands on, so a second or rebuilt server isn't another ship.</summary>
    private readonly Dictionary<EntityUid, ServerRecord> _servers = new();
    private int _spaceHunts;
    private bool _written;

    /// <summary>A ship or station with a research server: when that was first seen, whether it was ever a bought ship, and what was bought there when.</summary>
    private sealed class ServerRecord(TimeSpan since)
    {
        public readonly TimeSpan Since = since;
        public readonly List<(string Technology, TimeSpan At)> Bought = new();
        public bool Ship;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PostRound)
            Write();
    }

    /// <summary>A round that is restarted without an end screen is written down here.</summary>
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        Write();
        _points.Clear();
        _bought.Clear();
        _unlocked.Clear();
        _hunts.Clear();
        _ends.Clear();
        _servers.Clear();
        _spaceHunts = 0;
        _written = false;
    }

    #region Counting

    /// <summary>How many bought ships with a research server have been seen this round.</summary>
    public int Ships => _servers.Values.Count(server => server.Ship);

    public void CountPoints(WGPointSource source, int points)
    {
        if (points > 0)
            _points[source] = _points.GetValueOrDefault(source) + points;
    }

    /// <summary>Notes a research server that is there, looked for once a minute while hunts are on.</summary>
    public void SeeServer(EntityUid server)
    {
        // Before the round its clock still shows the last one's.
        if (_ticker.RunLevel == GameRunLevel.InRound)
            RecordOf(server);
    }

    public void CountPurchase(EntityUid server, string technology, int price)
    {
        var (count, points) = _bought.GetValueOrDefault(technology);
        _bought[technology] = (count + 1, points + price);
        RecordOf(server).Bought.Add((technology, _ticker.RoundDuration()));
    }

    public void CountHunt(int tier, bool inSpace)
    {
        _hunts[tier] = _hunts.GetValueOrDefault(tier) + 1;
        if (inSpace)
            _spaceHunts++;
    }

    public void CountEnd(WGBlueprintHuntEnd end)
    {
        // The last round's hunts end with its servers, after its tally was written.
        if (_hunts.Count == 0)
            return;

        _ends[end] = _ends.GetValueOrDefault(end) + 1;
    }

    /// <summary>Counts a pattern a Construct has unlocked.</summary>
    public void CountUnlock(string pattern)
    {
        _unlocked[pattern] = _unlocked.GetValueOrDefault(pattern) + 1;
    }

    private ServerRecord RecordOf(EntityUid server)
    {
        var place = Transform(server).GridUid ?? server;
        if (!_servers.TryGetValue(place, out var record))
            _servers[place] = record = new ServerRecord(_ticker.RoundDuration());

        record.Ship |= HasComp<ShuttleDeedComponent>(place);
        return record;
    }

    #endregion

    #region Writing

    private void Write()
    {
        if (_written || _points.Count == 0 && _bought.Count == 0 && _hunts.Count == 0)
            return;

        _written = true;
        foreach (var line in Lines())
        {
            Log.Info($"Round tally: {line}");
            _adminLog.Add(LogType.WGBlueprints, LogImpact.Low, $"Round tally: {line}");
        }
    }

    /// <summary>The round so far, as it goes in the log.</summary>
    public List<string> Lines()
    {
        var total = Math.Max(1L, _points.Values.Sum());
        var sources = Join(_points.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} {entry.Value} ({entry.Value * 100 / total}%)"));
        var bought = Join(_bought.OrderByDescending(entry => entry.Value.Count).Select(entry => $"{entry.Key} {entry.Value.Count}"));
        var spent = _bought.Values.Sum(entry => entry.Points);
        var unlocked = Join(_unlocked.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} {entry.Value}"));
        var started = _hunts.Values.Sum();
        var tiers = Join(_hunts.OrderBy(entry => entry.Key).Select(entry => $"tier {entry.Key} {entry.Value}"));
        var ends = Join(_ends.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} {entry.Value}"));

        var ships = _servers.Values.Where(server => server.Ship).ToList();
        var first = ships.Count(ship => ship.Bought.Any(buy => buy.Technology == FirstGoal && buy.At - ship.Since <= FirstGoalTime));
        var late = ships.Where(ship => ship.Since >= LateFrom).ToList();
        var lateDone = late.Count(ship => ship.Bought.Count(buy => buy.At - ship.Since <= LateGoalTime) >= LateGoal);
        return new List<string>
        {
            $"points by source: {sources}",
            $"bought for {spent} points: {bought}",
            $"unlocked by Constructs: {unlocked}",
            $"hunts: {started} started ({tiers}), {_spaceHunts} of them in space; ended: {ends}",
            $"ships with a research server: {ships.Count}, of which {first} bought {FirstGoal} within {FirstGoalTime.TotalMinutes} min of getting it",
            $"of those, got it after {LateFrom.TotalMinutes} min: {late.Count}, of which {lateDone} bought {LateGoal} technologies within {LateGoalTime.TotalMinutes} min",
        };
    }

    private static string Join(IEnumerable<string> entries)
    {
        var text = string.Join(", ", entries);
        return text.Length == 0 ? "none" : text;
    }

    #endregion
}
