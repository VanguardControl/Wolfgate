using Robust.Shared.Configuration;

namespace Content.Server._WG.EntityCensus;

/// <summary>Server cvars for <see cref="WGPresenceCensusSystem"/>.</summary>
[CVarDefs]
public sealed class WGPresenceCensusCVars
{
    /// <summary>Seconds between counts of who is on and what runs without them; 0 takes none.</summary>
    public static readonly CVarDef<float> Interval =
        CVarDef.Create("wg.census.presence_interval", 30f, CVar.SERVERONLY);

    /// <summary>Every this many counts, one is written to the log; 0 logs none.</summary>
    public static readonly CVarDef<int> LogEvery =
        CVarDef.Create("wg.census.presence_log_every", 10, CVar.SERVERONLY);

    /// <summary>Minutes without a key, a command or a press in a window before someone counts as idle.</summary>
    public static readonly CVarDef<float> IdleMinutes =
        CVarDef.Create("wg.census.presence_idle_minutes", 10f, CVar.SERVERONLY);

    /// <summary>A living player this near a ship, in metres, is using it.</summary>
    public static readonly CVarDef<float> ShipRange =
        CVarDef.Create("wg.census.presence_ship_range", 64f, CVar.SERVERONLY);

    /// <summary>The same for a ship docked at a station, where people pass by.</summary>
    public static readonly CVarDef<float> BerthRange =
        CVarDef.Create("wg.census.presence_berth_range", 10f, CVar.SERVERONLY);
}

/// <summary>What someone connected is doing.</summary>
public enum WGPersonState : byte
{
    Connecting,

    /// <summary>Held at the door in the join queue.</summary>
    Queued,
    Lobby,
    Ghost,
    Playing,
    Count,
}

/// <summary>What sort of NPC is thinking.</summary>
public enum WGNpcKind : byte
{
    /// <summary>Crew of an encounter's ship.</summary>
    EncounterCrew,

    /// <summary>Crew of anything else: stations, camps, hired guards.</summary>
    OtherCrew,

    /// <summary>An AI core or a drone's controller, which flies the grid it is on.</summary>
    ShipCore,

    /// <summary>A shuttle console, which thinks for its autopilot.</summary>
    Console,
    Turret,
    Trader,

    /// <summary>A creature on a planet that is no crew.</summary>
    Wildlife,
    Other,
    Count,
}

/// <summary>How far off the nearest living player is, in metres.</summary>
public enum WGNearness : byte
{
    Under500,
    Under1000,
    Under2000,
    Under3000,
    Under4500,
    Beyond,

    /// <summary>No living player is on the map.</summary>
    Nobody,
    Count,
}

/// <summary>What flies an AI ship.</summary>
public enum WGAiShipKind : byte
{
    Encounter,

    /// <summary>A drone or any other hull with a thinking core aboard.</summary>
    Core,
    Count,
}

/// <summary>Player ships nobody has used for a while, and what stands on them.</summary>
public record struct WGUnusedShips(int Hulls, int Entities);

/// <summary>One count of who is on the server and what runs with nobody near.</summary>
public sealed class WGPresenceCensus
{
    /// <summary>How many minutes a player ship has to go unused to count, one figure each.</summary>
    public static readonly int[] Minutes = { 5, 15, 30 };

    public TimeSpan Taken;

    public readonly int[] People = new int[(int) WGPersonState.Count];

    /// <summary>Those of <see cref="People"/> who have done nothing for <c>wg.census.presence_idle_minutes</c>.</summary>
    public readonly int[] Idle = new int[(int) WGPersonState.Count];

    /// <summary>NPCs that think, by kind and by how near a living player is.</summary>
    public readonly int[,] Npcs = new int[(int) WGNpcKind.Count, (int) WGNearness.Count];

    /// <summary>NPCs marked awake on a grid that is paused, which cost nothing.</summary>
    public readonly int[] NpcsPaused = new int[(int) WGNpcKind.Count];

    public readonly int[,] Ships = new int[(int) WGAiShipKind.Count, (int) WGNearness.Count];

    /// <summary>Encounter ships that are a simulated stand-in.</summary>
    public int Simulated;

    /// <summary>What keeps each spawned encounter ship from going back to simulation.</summary>
    public readonly Dictionary<string, int> Kept = new();

    public int PlayerShips;

    /// <summary>Player ships unused for each of <see cref="Minutes"/>, out in space [0] and docked at a station [1].</summary>
    public readonly WGUnusedShips[,] Unused = new WGUnusedShips[Minutes.Length, 2];

    /// <summary>Dead mobs without a mind lying on the ground, by where.</summary>
    public readonly int[] Bodies = new int[(int) WGCensusKind.Count];

    /// <summary>The same inside a container, such as a bag or a locker.</summary>
    public int BodiesStored;

    /// <summary>Milliseconds the count took.</summary>
    public double TookMs;
}
