using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Server._WG.JoinQueue;

/// <summary>Settings for opening more seats while the server has time to spare.</summary>
[CVarDefs]
public sealed class WGSeatLoadCVars
{
    private const string Dials = "seat-load";

    /// <summary>Whether more seats than <c>wg.join_queue.seats</c> open. Off, the server only says how many there would be.</summary>
    [WGDial(Dials)]
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.join_queue.load_seats", false, CVar.SERVERONLY);

    /// <summary>The most seats there may be then, up to the soft player cap. Below <c>wg.join_queue.seats</c> it opens none.</summary>
    [WGDial(Dials, Min = 0, Max = 1000)]
    public static readonly CVarDef<int> Most =
        CVarDef.Create("wg.join_queue.load_most_seats", 200, CVar.SERVERONLY);

    /// <summary>Milliseconds of work in a tick, on average, that the round may come to.</summary>
    [WGDial(Dials, Min = 0, Max = 100)]
    public static readonly CVarDef<float> LimitMs =
        CVarDef.Create("wg.join_queue.load_limit_ms", 28f, CVar.SERVERONLY);

    /// <summary>Milliseconds a player in the round adds to a tick, with the world around them.</summary>
    [WGDial(Dials, Min = 0.01, Max = 10)]
    public static readonly CVarDef<float> SeatMs =
        CVarDef.Create("wg.join_queue.load_seat_ms", 0.19f, CVar.SERVERONLY);

    /// <summary>The part of that which only shows over their first half hour. Room is left for it until then.</summary>
    [WGDial(Dials, Min = 0, Max = 10)]
    public static readonly CVarDef<float> LaterMs =
        CVarDef.Create("wg.join_queue.load_later_ms", 0.145f, CVar.SERVERONLY);

    /// <summary>Milliseconds a round adds to a tick by itself over its first four hours. Room is left for what is still to come.</summary>
    [WGDial(Dials, Min = 0, Max = 100)]
    public static readonly CVarDef<float> GrowthMs =
        CVarDef.Create("wg.join_queue.load_growth_ms", 11f, CVar.SERVERONLY);

    /// <summary>The most seats that open in a minute.</summary>
    [WGDial(Dials, Min = 0, Max = 1000)]
    public static readonly CVarDef<float> AMinute =
        CVarDef.Create("wg.join_queue.load_seats_a_minute", 3f, CVar.SERVERONLY);

    /// <summary>Seconds over which the work in a tick is averaged.</summary>
    [WGDial(Dials, Min = 1, Max = 3600)]
    public static readonly CVarDef<float> AverageSeconds =
        CVarDef.Create("wg.join_queue.load_average_seconds", 300f, CVar.SERVERONLY);
}
