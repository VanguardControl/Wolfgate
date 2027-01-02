using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.ColdStorage;

/// <summary>Raised on a grid when it starts going into stasis (true) and when everything on it is awake again (false).</summary>
[ByRefEvent]
public readonly record struct WGGridStasisChangedEvent(bool InStasis);

/// <summary>
/// Raised on a ship an NPC flies, awake or in stasis, and broadcast, at each look that finds nobody near it. A handler
/// that needs it to fly on all the same sets <see cref="FliesOn"/>, and must change nothing else.
/// </summary>
[ByRefEvent]
public record struct WGFarShipEvent(EntityUid Grid)
{
    public bool FliesOn;
}

/// <summary>Which grids may enter stasis, by who owns them.</summary>
public enum WGStasisPolicy : byte
{
    /// <summary>Never: a planet, FTL, vehicle cabin or rock.</summary>
    Never,

    /// <summary>No deed: a wreck, derelict or debris hull. Everything but walls and cables is paused.</summary>
    Ownerless,

    /// <summary>A ship with a deed or a registered owner: only with <see cref="WGStasisCVars.PlayerShips"/>, by ranges and a wait of its own.</summary>
    PlayerShip,

    /// <summary>A station or point of interest, most of them empty for most of a round: only with <see cref="WGStasisCVars.Stations"/>.</summary>
    Station,

    /// <summary>An encounter or crewed NPC ship: only with <see cref="WGStasisCVars.NpcShips"/>, off by default.</summary>
    NpcShip,
}

/// <summary>Where a grid is between awake and in stasis.</summary>
public enum WGGridStasisState : byte
{
    Awake,
    Pausing,
    Paused,
    Waking,
}

/// <summary>What <see cref="WGGridStasisSystem"/> knows about one grid.</summary>
public sealed class WGStasisGrid
{
    public EntityUid Grid;
    public WGStasisPolicy Policy;
    public WGGridStasisState State;

    /// <summary>Since when nobody has attended it; null while someone does.</summary>
    public TimeSpan? IdleSince;

    /// <summary>A player's ship that was due to sleep when last looked at, but for a crew or a machine at work aboard.</summary>
    public bool AtWork;

    /// <summary>Metres to the nearest attendee of its dock group at the last look; 0 for someone aboard.</summary>
    public float Distance = float.MaxValue;

    /// <summary>Woken ahead of the budget, up to <see cref="WGGridStasisSystem.UrgentCeilingMs"/> a tick.</summary>
    public bool Urgent;

    /// <summary>Times it has gone into stasis since stasis was last turned on.</summary>
    public int Cycles;

    /// <summary>What this grid paused, in the order it went: mobs last.</summary>
    public readonly List<EntityUid> Paused = new();

    /// <summary>When each of <see cref="Paused"/> was paused, at the same index.</summary>
    public readonly List<TimeSpan> PausedAt = new();

    /// <summary>The grid's own children to pause, things first and mobs after.</summary>
    public readonly List<EntityUid> Tops = new();

    /// <summary>How far along <see cref="Tops"/> it is while pausing, and <see cref="Paused"/> while waking.</summary>
    public int Cursor;
    public bool Gathered;
    public TimeSpan NextSweep;

    /// <summary>The map the grid was on when it began going into stasis.</summary>
    public EntityUid? Map;

    /// <summary>When that map was resumed after a pause, which unpaused everything on it; null if it wasn't.</summary>
    public TimeSpan? ResumedAt;

    /// <summary>The plant last woken, and how many cycles it has still to grow for its time away.</summary>
    public (EntityUid Plant, int Cycles) Growing;

    /// <summary>When it last began going into stasis.</summary>
    public TimeSpan PausedSince;

    /// <summary>It went into stasis with an NPC at the helm: it wakes from further off, and its hull is stopped meanwhile.</summary>
    public bool Far;

    /// <summary>What it steered for and fired at as it went into stasis with an NPC at the helm.</summary>
    public readonly List<EntityUid> Goals = new();

    /// <summary>The speed and spin its hull was stopped from, given back when it wakes.</summary>
    public (Vector2 Linear, float Angular)? Way;

    /// <summary>The middle of its hull at the last look, if an NPC flies it.</summary>
    public MapCoordinates Centre;

    /// <summary>The square of the distance in metres from there to the nearest viewer.</summary>
    public float NearestSquared = float.MaxValue;
}
