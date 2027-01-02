using Content.Shared._WG.Blueprints;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Blueprints;

/// <summary>On a research server: its running hunt, whichever console started it, and how the last one ended.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintServerComponent : Component
{
    [ViewVariables]
    public WGBlueprintHunt? Hunt;

    /// <summary>When the last hunt that has to be waited after ended.</summary>
    [ViewVariables]
    public TimeSpan? WaitFrom;

    [ViewVariables]
    public string? Outcome;

    /// <summary>The hunt <see cref="Outcome"/> is about, which decides who may read where it went.</summary>
    public WGBlueprintHunt? LastHunt;
}

/// <summary>On a grid that has hunted: what a second or rebuilt research server aboard can't get round.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintGridComponent : Component
{
    /// <summary>When the last hunt aboard that has to be waited after ended.</summary>
    [ViewVariables]
    public TimeSpan? WaitFrom;

    /// <summary>Shards opened artifacts have given up aboard this round.</summary>
    [ViewVariables]
    public int ArtifactShards;

    /// <summary>The patterns of those shards, so no two artifacts hold the same one.</summary>
    [ViewVariables]
    public HashSet<string> ArtifactPatterns = new();
}

/// <summary>On a crate or locker that came with a world's site, so a hunt never uses one a player brought.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintHidingPlaceComponent : Component;

/// <summary>On a ground whose sites' crates and lockers have been marked as hiding places.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintGroundComponent : Component;

/// <summary>On the encounter of a derelict placed for a hunt.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintDerelictComponent : Component
{
    /// <summary>Whether its hunt is over, so it goes once nobody has any business there.</summary>
    [ViewVariables]
    public bool Done;

    /// <summary>Since when nobody has been aboard or near, once it is done.</summary>
    [ViewVariables]
    public TimeSpan? Quiet;
}

/// <summary>A running hunt: where it is, whose it is and the shards still out.</summary>
public sealed class WGBlueprintHunt
{
    /// <summary>Tells a window which hunt it was sent the place of.</summary>
    public int Id;

    public int Tier;
    public List<ProtoId<WGBlueprintPatternPrototype>> Patterns = new();
    public HashSet<EntityUid> Shards = new();

    /// <summary>Patterns whose shards wait for the derelict to be there for real.</summary>
    public List<ProtoId<WGBlueprintPatternPrototype>> Pending = new();

    /// <summary>The site on a world, or -1 for a derelict in space.</summary>
    public EntityUid Ground;
    public int SiteIndex = -1;

    /// <summary>The derelict's encounter, and its hull once that is there for real.</summary>
    public EntityUid? Encounter;
    public EntityUid? Derelict;

    /// <summary>The names the console shows, kept for when the place itself is gone, and its middle.</summary>
    public string Site = string.Empty;
    public string World = string.Empty;
    public MapCoordinates Position = MapCoordinates.Nullspace;

    /// <summary>The ground chunks under the site, held loaded until it is given back.</summary>
    public List<Vector2i> HeldChunks = new();
    public List<EntityUid> Guards = new();

    /// <summary>Whether the site has been given back while the hunt runs on, as no shard is left in it, and since when.</summary>
    public bool SiteReleased;
    public TimeSpan ReleasedAt;

    /// <summary>The shards that were at the site when it was last looked at. Only these can be lost with it.</summary>
    public HashSet<EntityUid> There = new();

    /// <summary>Whether a shard has left the site, so it has been searched.</summary>
    public bool Searched;

    /// <summary>The squares of the site with no shard in them, in the order decoding arrays rule them out.</summary>
    public Box2i? Area;
    public List<int> EmptySquares = new();

    /// <summary>When the crew must have reached the site, and once somebody has, when the hunt ends.</summary>
    public TimeSpan ArriveBy;
    public TimeSpan? EndsAt;
    public bool Warned;

    /// <summary>The share of the fee and of the guards for the crew's number when the hunt was paid for.</summary>
    public float CrewShare = 1f;

    /// <summary>When the sector is told of the find; null when it won't be, or was.</summary>
    public TimeSpan? SignalAt;

    /// <summary>When the sector was told.</summary>
    public TimeSpan? SignalledAt;

    /// <summary>
    /// Who paid, as a player and character and as the body that did, and the grid of the console it was paid at. The names are
    /// the one the character had and any it was given since.
    /// </summary>
    public NetUserId? PayerUser;
    public (int Slot, HashSet<string> Names)? PayerCharacter;
    public EntityUid PayerBody;
    public string PayerName = string.Empty;
    public EntityUid? Ship;
    public int FromPoints;
    public int FromBank;

    /// <summary>Shards that went with the site when that was lost.</summary>
    public int Lost;

    /// <summary>The waypoint on the hunters' ship, and that ship; not placed again once they have deleted it.</summary>
    public int? Waypoint;
    public EntityUid WaypointShip;
    public bool WaypointTried;
}

/// <summary>Why a hunt ended.</summary>
public enum WGBlueprintHuntEnd : byte
{
    /// <summary>Every shard was decoded or is gone.</summary>
    Recovered,
    Abandoned,
    NeverArrived,
    OutOfTime,

    /// <summary>The shards were all taken, but not decoded within the time for it.</summary>
    TimeUp,

    /// <summary>The game took the world or derelict away with shards still there. Only this gives a fee back.</summary>
    SiteLost,

    /// <summary>Somebody destroyed the derelict with shards still aboard.</summary>
    Destroyed,
    ServerLost,
    SwitchedOff,
}
