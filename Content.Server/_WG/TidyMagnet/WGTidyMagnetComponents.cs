using Content.Shared._WG.TidyMagnet;
using Content.Shared.Whitelist;

namespace Content.Server._WG.TidyMagnet;

/// <summary>
/// A magnet that picks loose items off the floor in its area and brings them to a target: a rack or table, a disposal
/// unit, a crate or other storage, or a spot on the floor. With <see cref="WGHullTidyMagnetComponent"/> it clears the
/// outside of its ship instead.
/// </summary>
[RegisterComponent]
public sealed partial class WGTidyMagnetComponent : Component
{
    [DataField] public WGTidyMagnetSettings Settings = new();

    /// <summary>The linked rack, table, disposal unit or storage.</summary>
    [DataField] public EntityUid? Target;

    /// <summary>The linked floor tile, used while <see cref="Target"/> is empty.</summary>
    [DataField] public Vector2i? TargetTile;

    /// <summary>The linked target went away. The magnet stops until it is linked again.</summary>
    [DataField] public bool TargetLost;

    /// <summary>Items the machine never takes, on top of the ones no tidy magnet takes.</summary>
    [DataField] public EntityWhitelist? Blacklist;

    /// <summary>The furthest its area may be set to reach, in metres.</summary>
    [DataField] public float MaxReach = 12f;

    /// <summary>The furthest its target may stand from it, in metres.</summary>
    [DataField] public float TargetRange = 16f;

    /// <summary>How often it looks over its area.</summary>
    [DataField] public TimeSpan ScanInterval = TimeSpan.FromSeconds(5);

    /// <summary>Items it moves at once.</summary>
    [DataField] public int MaxPulls = 3;

    /// <summary>Seconds an item is held before it flies, plus <see cref="PullTimePerMetre"/> for each metre out.</summary>
    [DataField] public float PullTimeBase = 0.8f;
    [DataField] public float PullTimePerMetre = 0.03f;

    /// <summary>People this close to an item, in metres, start its lying time again.</summary>
    [DataField] public float PeopleRange = 2f;

    /// <summary>A disposal unit never gets an item worth more than this, in thalers.</summary>
    [DataField] public float DisposalMaxPrice = 250f;

    [DataField] public float IdleLoad = 200f;
    [DataField] public float WorkingLoad = 4000f;

    public WGTidyMagnetStatus Status = WGTidyMagnetStatus.Off;
    public TimeSpan NextScan;
    public TimeSpan NextPickup;
    public uint ScanCount;

    /// <summary>Items being held right now, and when each is due to fly.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> Pulling = new();

    /// <summary>Items that lay long enough at the last scan, nearest first.</summary>
    public readonly List<EntityUid> Ready = new();

    /// <summary>When each item in the area was first seen where it lies now.</summary>
    public readonly Dictionary<EntityUid, WGTidySeen> Seen = new();
}

/// <summary>Where a magnet saw an item, since when, and at which scan it last did.</summary>
public record struct WGTidySeen(System.Numerics.Vector2 Position, TimeSpan Since, uint Scan);

/// <summary>
/// Makes a tidy magnet clear the outside of its own ship: the hull's tiles that are open to space, and what drifts
/// within a few metres of them. Never the inside, another grid, or anything near a person outside.
/// </summary>
[RegisterComponent]
public sealed partial class WGHullTidyMagnetComponent : Component
{
    /// <summary>How far from the hull an item may drift, in metres.</summary>
    [DataField] public float HullMargin = 4f;

    /// <summary>Drifting items this close to another grid are left alone, in metres.</summary>
    [DataField] public float OtherGridRange = 6f;

    /// <summary>The ship counts as moving above these, in metres and radians per second.</summary>
    [DataField] public float MaxSpeed = 1.5f;
    [DataField] public float MaxSpin = 0.2f;

    /// <summary>A pass started by hand ends after this long, even if something is still waiting.</summary>
    [DataField] public TimeSpan PassLimit = TimeSpan.FromMinutes(5);

    /// <summary>How long a map of the ship's outside is used before it is drawn again.</summary>
    [DataField] public TimeSpan OutsideAge = TimeSpan.FromSeconds(30);

    /// <summary>When the pass started by hand ends; null when none is running.</summary>
    public TimeSpan? PassEnd;
    public TimeSpan LastMoved;
    public TimeSpan NextOutside;

    /// <summary>The ship <see cref="Outside"/> and <see cref="Inside"/> were drawn for.</summary>
    public EntityUid? MappedGrid;

    /// <summary>Tiles open to space, and the hull walls beside them.</summary>
    public readonly HashSet<Vector2i> Outside = new();

    /// <summary>Tiles seen enclosed at any time. They stay inside when the hull is breached.</summary>
    public readonly HashSet<Vector2i> Inside = new();
}

/// <summary>On a multitool used on a tidy magnet: what it is used on next becomes that magnet's target.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGTidyMagnetLinkComponent : Component
{
    public EntityUid Magnet;
    public TimeSpan Expires;
}
