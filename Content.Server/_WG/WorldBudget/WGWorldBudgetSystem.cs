using Content.Server._WG.Dormancy;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.WorldBudget;

/// <summary>
/// Saves work while the server is busy: what nobody is near is put away sooner, and some background jobs run half as
/// often. It never holds back encounters, events, drones or wildlife.
/// </summary>
/// <remarks>
/// It only says what applies now. A system with such a wait multiplies it by <see cref="WaitShare"/>, or by
/// <see cref="ShipShare"/> for a player's ship, and one with such a job multiplies its interval by <see cref="JobPace"/>,
/// provided the job goes by the time that has passed.
/// </remarks>
public sealed partial class WGWorldBudgetSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGTickWatchSystem _ticks = default!;

    /// <summary>How many times longer a background job waits while the server is busy.</summary>
    public const int SlowPace = 2;

    /// <summary>The least that is left of a wait, whatever the setting says.</summary>
    public const float LeastShare = 0.1f;

    /// <summary>The most milliseconds a single tick counts for, as a hitch says nothing about the ticks around it.</summary>
    private const float LongestCounted = 100f;

    private static readonly Gauge OnGauge = Metrics.CreateGauge(
        "wg_world_budget_on",
        "Whether something that saves work on a busy server is on, 1 or 0",
        new GaugeConfiguration { LabelNames = ["what"] });

    private readonly WGLoadSwitch _waits = new();
    private readonly WGLoadSwitch _ships = new();
    private readonly WGLoadSwitch _jobs = new();
    private GameTick _counted;
    private float _waitsMs;
    private float _waitShare;
    private float _shipsMs;
    private float _shipShare;
    private float _jobsMs;
    private float _averageSeconds;
    private float _calmSeconds;

    /// <summary>Milliseconds of work in a tick, on average.</summary>
    public float TickMs { get; private set; }

    /// <summary>What the wait before something nobody is near is put away is multiplied by: 1, or less while the server is busy.</summary>
    public float WaitShare => _waits.On ? _waitShare : 1f;

    /// <summary>The same for the wait before the empty ship of a player sleeps, which has a limit and a share of its own.</summary>
    public float ShipShare => _ships.On ? _shipShare : 1f;

    /// <summary>What the interval of a background job is multiplied by: 1, or <see cref="SlowPace"/> while the server is busy.</summary>
    public int JobPace => _jobs.On ? SlowPace : 1;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGWorldBudgetCVars.WaitsMs, value => _waitsMs = value, true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.WaitShare, value => _waitShare = ShareOf(value), true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.ShipsMs, value => _shipsMs = value, true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.ShipShare, value => _shipShare = ShareOf(value), true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.JobsMs, value => _jobsMs = value, true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.AverageSeconds, value => _averageSeconds = value > 1f ? value : 1f, true);
        Subs.CVar(_cfg, WGWorldBudgetCVars.CalmSeconds, value => _calmSeconds = value > 0f ? value : 0f, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var (tick, ms, _) = _ticks.Latest;
        if (tick == _counted)
            return;

        _counted = tick;
        TickMs += (MathF.Min((float) ms, LongestCounted) - TickMs) * MathF.Min(1f, frameTime / _averageSeconds);
        Look(_waits, "waits", _waitsMs, frameTime);
        Look(_ships, "ships", _shipsMs, frameTime);
        Look(_jobs, "jobs", _jobsMs, frameTime);
    }

    private static float ShareOf(float value) => value > 0f ? Math.Clamp(value, LeastShare, 1f) : 1f;

    private void Look(WGLoadSwitch measure, string what, float limit, float seconds)
    {
        if (!measure.Look(TickMs, limit, seconds, _calmSeconds))
            return;

        OnGauge.WithLabels(what).Set(measure.On ? 1 : 0);
        Log.Info($"Saving work on {what}: {(measure.On ? "on" : "off")}, at {TickMs:0.0} ms a tick.");
    }
}
