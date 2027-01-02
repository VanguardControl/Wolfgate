using System.Linq;

namespace Content.Server._WG.JoinQueue;

/// <summary>What the seats go by when they follow the load.</summary>
/// <param name="Least">Seats there are however busy the server is.</param>
/// <param name="Most">The most there may be.</param>
/// <param name="LimitMs">Milliseconds of work in a tick, on average, that the round may come to.</param>
/// <param name="SeatMs">What a player in the round adds to that.</param>
/// <param name="LaterMs">The part of it which only shows over <see cref="WGSeatPlanner.Ramp"/>.</param>
/// <param name="GrowthMs">What a round adds by itself as it goes on, counted from its start.</param>
/// <param name="AMinute">The most seats that open in a minute.</param>
public readonly record struct WGSeatPlanRules(
    int Least,
    int Most,
    float LimitMs,
    float SeatMs,
    float LaterMs,
    float GrowthMs,
    float AMinute);

/// <summary>How many seats there may be, and what that was worked out from.</summary>
/// <param name="TickMs">Work in a tick, on average.</param>
/// <param name="GrowthMs">What the round is still expected to add by itself.</param>
/// <param name="JoinersMs">What those who just joined are still expected to add.</param>
public readonly record struct WGSeatPlan(int Seats, float TickMs, float GrowthMs, float JoinersMs);

/// <summary>
/// Works out how many seats a round can take from how busy the server is. It leaves room for what the round and its newest
/// players will still add, and never closes a seat someone has.
/// </summary>
public sealed class WGSeatPlanner
{
    /// <summary>How long it takes until everything a player adds shows in the tick.</summary>
    public static readonly TimeSpan Ramp = TimeSpan.FromMinutes(30);

    /// <summary>The most milliseconds a single tick counts for, as a hitch says nothing about the ticks around it.</summary>
    private const double LongestCounted = 100;

    /// <summary>The share of a round's growth that is still to come at the start of each hour, measured over six evenings.</summary>
    private static readonly float[] ToCome = { 1f, 0.55f, 0.27f, 0.12f, 0f };

    /// <summary>When more or fewer seats were taken than before, over the last <see cref="Ramp"/>.</summary>
    private readonly Queue<(TimeSpan At, int More)> _changes = new();

    private TimeSpan _clock;
    private int? _taken;
    private double _tickMs;
    private double _weight;
    private double _seats;

    /// <summary>A round begins. What those who are in it from the start will still add is part of its growth.</summary>
    public void Restart()
    {
        _changes.Clear();
        _taken = null;
        _tickMs = _weight = _seats = 0;
    }

    /// <summary>Seats open from this many on, a few at a time, however many the plan had come to.</summary>
    public void StartFrom(int seats)
    {
        _seats = seats;
    }

    /// <summary>Notes the work of a tick.</summary>
    public void Note(double ms, TimeSpan passed, TimeSpan average)
    {
        var share = average > passed ? 1 - Math.Exp(-(passed / average)) : 1;
        _tickMs += (Math.Min(ms, LongestCounted) - _tickMs) * share;
        _weight += (1 - _weight) * share;
    }

    /// <param name="taken">Seats that are taken, held for someone or on offer.</param>
    /// <param name="age">How long the round has been going.</param>
    /// <param name="passed">The time since the last look.</param>
    public WGSeatPlan Look(WGSeatPlanRules rules, int taken, TimeSpan age, TimeSpan passed)
    {
        // The average starts at nothing, so it is measured by how much of it there is.
        var tick = _weight > 0 ? _tickMs / _weight : 0;
        var growth = rules.GrowthMs * StillToCome(age);
        var joiners = rules.LaterMs * NewPlayers(taken, passed);
        var spare = _weight > 0 ? rules.LimitMs - tick - growth - joiners : 0;

        var most = Math.Max(rules.Least, rules.Most);
        var room = spare > 0 && rules.SeatMs > 0 ? (int) Math.Min(spare / rules.SeatMs, most) : 0;
        var may = Math.Clamp(taken + room, rules.Least, most);
        var opened = rules.AMinute > 0 ? rules.AMinute * passed.TotalMinutes : 0;
        _seats = Math.Min(may, Math.Max(_seats, rules.Least) + opened);
        return new WGSeatPlan((int) _seats, (float) tick, growth, joiners);
    }

    /// <summary>The share of a round's growth that is still to come at some age.</summary>
    public static float StillToCome(TimeSpan age)
    {
        var hours = Math.Clamp(age.TotalHours, 0, ToCome.Length - 1);
        var hour = Math.Min((int) hours, ToCome.Length - 2);
        return (float) (ToCome[hour] + (ToCome[hour + 1] - ToCome[hour]) * (hours - hour));
    }

    /// <summary>How many more seats are taken than the tick shows yet. Those who leave count against those who join.</summary>
    private float NewPlayers(int taken, TimeSpan passed)
    {
        _clock += passed;
        if (_taken is { } before && taken != before)
            _changes.Enqueue((_clock, taken - before));

        _taken = taken;
        while (_changes.TryPeek(out var oldest) && _clock - oldest.At >= Ramp)
        {
            _changes.Dequeue();
        }

        return (float) Math.Max(0, _changes.Sum(change => change.More * (1 - (_clock - change.At) / Ramp)));
    }
}
