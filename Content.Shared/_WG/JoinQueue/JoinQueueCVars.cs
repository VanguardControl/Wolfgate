using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.JoinQueue;

/// <summary>Settings for the seats in a round, and for the queue players wait in when nobody more can connect.</summary>
[CVarDefs]
public sealed class JoinQueueCVars
{
    /// <summary>Whether a full server queues players. Off, it refuses them as before and there are no seats.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.join_queue.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// How many players may have a body in the round at once, and never more than the soft player cap. Everyone else waits
    /// in the lobby or as a ghost. 0 turns seats off, and the soft cap then goes by everyone connected.
    /// </summary>
    [WGDial("join-queue", Min = 0, Max = 1000)]
    public static readonly CVarDef<int> Seats =
        CVarDef.Create("wg.join_queue.seats", 140, CVar.SERVERONLY);

    /// <summary>How many players may be connected on top of the seats. Past it they wait on the queue screen.</summary>
    [WGDial("join-queue", Min = 0, Max = 1000)]
    public static readonly CVarDef<int> WaitingRoom =
        CVarDef.Create("wg.join_queue.waiting_room", 100, CVar.SERVERONLY);

    /// <summary>Seconds a player has to take the seat they are offered, before it goes to the next in line.</summary>
    [WGDial("join-queue", Min = 10, Max = 3600)]
    public static readonly CVarDef<float> OfferSeconds =
        CVarDef.Create("wg.join_queue.offer_seconds", 120f, CVar.SERVERONLY);

    /// <summary>
    /// Minutes a seat may be without a body while others wait for one, before it goes to the next in line. 0 never takes
    /// a seat back.
    /// </summary>
    [WGDial("join-queue", Min = 0, Max = 1440)]
    public static readonly CVarDef<float> SeatEmptyMinutes =
        CVarDef.Create("wg.join_queue.seat_empty_minutes", 10f, CVar.SERVERONLY);

    /// <summary>Most players the queue screen holds; past it the server refuses the connection.</summary>
    [WGDial("join-queue", Min = 0, Max = 1000)]
    public static readonly CVarDef<int> MaxSize =
        CVarDef.Create("wg.join_queue.max_size", 50, CVar.SERVERONLY);

    /// <summary>Seconds a waiting player who disconnects keeps their place.</summary>
    [WGDial("join-queue", Min = 0, Max = 3600)]
    public static readonly CVarDef<float> HoldSeconds =
        CVarDef.Create("wg.join_queue.hold_seconds", 120f, CVar.SERVERONLY);

    /// <summary>
    /// Whether the player count the hub and launcher show includes waiting players, so a full server with a queue
    /// reads over its cap (120/100). Off, it leaves out everyone in line.
    /// </summary>
    public static readonly CVarDef<bool> CountInStatus =
        CVarDef.Create("wg.join_queue.count_in_status", true, CVar.SERVERONLY);

    /// <summary>
    /// Minutes a player may sit inactive in the lobby while others wait on the queue screen, before they are disconnected
    /// to make room. 0 never disconnects anyone.
    /// </summary>
    [WGDial("join-queue", Min = 0, Max = 1440)]
    public static readonly CVarDef<float> LobbyIdleMinutes =
        CVarDef.Create("wg.join_queue.lobby_idle_minutes", 10f, CVar.SERVERONLY);
}
