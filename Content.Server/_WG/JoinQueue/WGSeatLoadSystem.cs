using Content.Server._WG.Dormancy;
using Content.Server.GameTicking;
using Content.Shared._WG.JoinQueue;
using Content.Shared.CCVar;
using Prometheus;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.JoinQueue;

/// <summary>
/// Opens more seats while the server has time to spare, or only says how many there would be while that is turned off.
/// <see cref="WGSeatPlanner"/> works them out.
/// </summary>
public sealed partial class WGSeatLoadSystem : EntitySystem
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SayEvery = TimeSpan.FromMinutes(5);

    private static readonly Gauge SeatGauge = Metrics.CreateGauge(
        "wg_seats",
        "Seats in the round: open, taken or on offer, and as many as there would be by the load. Waiting is who is in line and would take one now.",
        "what");

    private static readonly Gauge LoadGauge = Metrics.CreateGauge(
        "wg_seats_load_ms",
        "Milliseconds of work in a tick that the seats go by: the limit, the tick now, and what the round and its newest players will still add.",
        "part");

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private JoinQueueManager _queue = default!;
    [Dependency] private WGSeatSystem _seats = default!;
    [Dependency] private WGTickWatchSystem _ticks = default!;

    private readonly WGSeatPlanner _planner = new();
    private GameTick _counted;
    private TimeSpan _lastLook;
    private TimeSpan _nextSay;
    private int _said;
    private bool _followed;

    /// <summary>How many seats there may be by the load, or null without a round or without seats.</summary>
    public WGSeatPlan? Plan { get; private set; }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_seats.Running)
        {
            if (Plan != null)
                Stop();

            return;
        }

        var now = _timing.CurTime;
        if (Plan == null)
        {
            _planner.Restart();
            _lastLook = now;
        }

        var (tick, ms, _) = _ticks.Latest;
        if (tick != _counted)
        {
            _counted = tick;
            var average = _cfg.GetCVar(WGSeatLoadCVars.AverageSeconds);
            _planner.Note(ms, TimeSpan.FromSeconds(frameTime), TimeSpan.FromSeconds(average > 1f ? Math.Min(average, 3600f) : 1f));
        }

        if (Plan == null || now - _lastLook >= LookEvery)
            Look(now);
    }

    private void Look(TimeSpan now)
    {
        var rules = Rules();
        var follows = _cfg.GetCVar(WGSeatLoadCVars.Enabled);
        // While that is off, the plan gets ahead of the seats there are. They don't all open at once when it is turned on.
        if (follows && !_followed)
            _planner.StartFrom(_seats.Used);

        _followed = follows;
        var plan = _planner.Look(rules, _seats.Used, _ticker.RoundDuration(), now - _lastLook);
        _lastLook = now;
        Plan = plan;
        _queue.ExtraSeats = follows ? plan.Seats - rules.Least : 0;

        SeatGauge.WithLabels("open").Set(_queue.Seats);
        SeatGauge.WithLabels("taken").Set(_seats.Used);
        SeatGauge.WithLabels("by_load").Set(plan.Seats);
        SeatGauge.WithLabels("waiting").Set(_seats.ReadyInLine);
        LoadGauge.WithLabels("limit").Set(rules.LimitMs);
        LoadGauge.WithLabels("tick").Set(plan.TickMs);
        LoadGauge.WithLabels("round").Set(plan.GrowthMs);
        LoadGauge.WithLabels("players").Set(plan.JoinersMs);

        if (plan.Seats == _said || now < _nextSay)
            return;

        _said = plan.Seats;
        _nextSay = now + SayEvery;
        Log.Info($"{(follows ? "Seats by the load" : "Seats there would be by the load")}: {plan.Seats}, with {_seats.Used} taken and "
            + $"{_seats.ReadyInLine} in line. A tick takes {plan.TickMs:0.0} ms, the round will still add {plan.GrowthMs:0.0} "
            + $"and its newest players {plan.JoinersMs:0.0}, and {rules.LimitMs:0.0} is the limit.");
    }

    private void Stop()
    {
        Plan = null;
        _said = 0;
        _nextSay = TimeSpan.Zero;
        _queue.ExtraSeats = 0;
        foreach (var labels in SeatGauge.GetAllLabelValues())
        {
            SeatGauge.WithLabels(labels).Set(0);
        }
    }

    private WGSeatPlanRules Rules()
    {
        var cap = _cfg.GetCVar(CCVars.SoftMaxPlayers);
        return new WGSeatPlanRules(
            Math.Min(_cfg.GetCVar(JoinQueueCVars.Seats), cap),
            Math.Min(_cfg.GetCVar(WGSeatLoadCVars.Most), cap),
            _cfg.GetCVar(WGSeatLoadCVars.LimitMs),
            _cfg.GetCVar(WGSeatLoadCVars.SeatMs),
            _cfg.GetCVar(WGSeatLoadCVars.LaterMs),
            _cfg.GetCVar(WGSeatLoadCVars.GrowthMs),
            _cfg.GetCVar(WGSeatLoadCVars.AMinute));
    }
}
