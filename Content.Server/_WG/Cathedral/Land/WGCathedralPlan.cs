using Content.Shared._WG.Cathedral.Land;
using System.Numerics;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>What the Shard's plan puts on one tile.</summary>
public enum WGCathedralCell : byte
{
    /// <summary>A road, five tiles wide.</summary>
    Road,

    /// <summary>The bare strip along a road, where its lamps stand.</summary>
    Verge,

    /// <summary>A footpath: the Round, a lane, the paths in a graveyard.</summary>
    Path,

    /// <summary>A plank way over the marsh.</summary>
    Bridge,

    /// <summary>A grave beside a road. Its stone lifts as the world opens.</summary>
    Grave,

    /// <summary>A grave with nobody in it, deep enough to stand in.</summary>
    OpenGrave,

    /// <summary>The trodden ground of a chapel's yard.</summary>
    Yard,

    /// <summary>A grave in a yard, whose stone stays where it is.</summary>
    YardGrave,

    /// <summary>In the box of a place with a map of its own, which says what is there.</summary>
    Built,

    /// <summary>The same, where people walk.</summary>
    Walk,

    /// <summary>A hedge beside a lane.</summary>
    Hedge,

    /// <summary>A dead tree.</summary>
    Tree,

    /// <summary>A small dead tree.</summary>
    Sapling,

    /// <summary>The marsh's black water.</summary>
    Marsh,

    /// <summary>Reeds at the marsh's edge.</summary>
    Reeds,

    /// <summary>The bare plate round the church.</summary>
    Close,

    /// <summary>The apron of the Mirror Dock.</summary>
    Mirror,

    /// <summary>The ground of the Field of Candles.</summary>
    Candles,

    /// <summary>Where the Convoy goes: nothing grows on it.</summary>
    Track,

    /// <summary>What the Convoy has worn into the ground.</summary>
    Rut,

    /// <summary>No ground at all: a way down.</summary>
    Hole,

    /// <summary>A passage in the crypts.</summary>
    Passage,

    /// <summary>A side cell in the crypts.</summary>
    CryptCell,

    /// <summary>The black floor of the round room under the crossing.</summary>
    Round,

    /// <summary>Plain wall beside a passage.</summary>
    CryptWall,

    /// <summary>Wall beside a passage, cut into shelves.</summary>
    Shelf,

    /// <summary>The wall of the round room, which nobody built.</summary>
    BlackWall,
}

/// <summary>Something the plan stands on a tile that has to keep its state, and so is no part of the biome.</summary>
public enum WGCathedralFitting : byte
{
    Lamp,
    Well,
    Shoes,

    /// <summary>Two things that come again on the road that repeats: a cart with a wheel off, and a stone with a name on it.</summary>
    Cart,
    Stone,
}

/// <summary>A place of the plan's that isn't a chapel.</summary>
public enum WGCathedralSiteKind : byte
{
    Village,
    Well,
    Yard,
    Landing,
    Marsh,
    Mirror,
    Candles,
    Torn,

    /// <summary>A few things beside a road that say what happened there. Each is seen once.</summary>
    Scene,

    /// <summary>A side room of the crypts.</summary>
    Cell,

    /// <summary>A side room of the crypts behind a shelf, where somebody hides. One to each passage.</summary>
    Hide,

    /// <summary>The room at the foot of a stair to the crypts.</summary>
    Foot,

    /// <summary>The room behind the doors of the villages, in rock that no passage comes near.</summary>
    OneRoom,

    /// <summary>The hut on posts in the marsh.</summary>
    Hut,
}

/// <summary>One fitting, and how many quarters it is turned from the south, anticlockwise.</summary>
public readonly record struct WGCathedralFittingSite(WGCathedralFitting Kind, Vector2i Tile, int Quarter = 0);

/// <summary>A chapel's place: its middle, the turn that brings its door to the road, and the road it stands by.</summary>
public readonly record struct WGCathedralChapelSite(WGCathedralChapelKind Kind, int Road, Vector2i Centre, int Quarter);

/// <summary>One of the plan's places: its field, its box and its middle tile, with its map and turn if it has one.</summary>
public readonly record struct WGCathedralSite(WGCathedralSiteKind Kind, int Field, Box2i Bounds, Vector2i Heart, WGCathedralBuildingPrototype? Map = null, int Quarter = 0);

/// <summary>One of the Convoy's stops: its middle, and the turn that brings what faces south to face the way it goes.</summary>
public readonly record struct WGConvoyStop(Vector2i At, int Quarter);

/// <summary>A stair to the crypts, the same tile on both levels, and the ground tile beside it that it comes out on.</summary>
public readonly record struct WGCathedralStair(Vector2i Tile, Vector2i Exit);

/// <summary>The maps the plan leaves room for.</summary>
public sealed class WGCathedralMaps
{
    public required WGCathedralBuildingPrototype Church { get; init; }
    public required IReadOnlyDictionary<WGCathedralChapelKind, WGCathedralBuildingPrototype> Chapels { get; init; }

    /// <summary>What stands in the plan's other places, of each kind the ones to choose from.</summary>
    public required IReadOnlyDictionary<WGCathedralSiteKind, WGCathedralBuildingPrototype[]> Places { get; init; }

    /// <summary>The rooms under them, by ID.</summary>
    public required IReadOnlyDictionary<string, WGCathedralBuildingPrototype> Under { get; init; }
}

/// <summary>A road from the ring round the church to the last trees.</summary>
public sealed class WGCathedralRoad
{
    /// <summary>Its number, going round anticlockwise. The road three on is this one turned half round.</summary>
    public required int Index;

    /// <summary>Its bearing from the church, in radians.</summary>
    public required float Bearing;

    /// <summary>Its middle, a point to each tile of its length, from the church outward.</summary>
    public required Vector2[] Line;

    /// <summary>The tiles its lamps stand on, from the church outward.</summary>
    public required Vector2i[] Lamps;

    private Vector2[]? _walked;

    /// <summary>The way people take along it, a point to about each tile: its middle, or round the stretch that repeats.</summary>
    public Vector2[] Walked
    {
        get => _walked ?? Line;
        set => _walked = value;
    }
}

/// <summary>Where everything on the Shard lies, in tiles from the middle of the church. The same seed gives the same plan.</summary>
public sealed class WGCathedralPlan
{
    /// <summary>The world's radius.</summary>
    public required int Radius { get; init; }

    /// <summary>What to lay where on the ground.</summary>
    public readonly Dictionary<Vector2i, WGCathedralCell> Cells = new(65536);

    /// <summary>The same for the level below.</summary>
    public readonly Dictionary<Vector2i, WGCathedralCell> Crypts = new(16384);

    /// <summary>The roads, in order round the church.</summary>
    public WGCathedralRoad[] Roads = Array.Empty<WGCathedralRoad>();

    /// <summary>The chapels, one to each road, in the same order.</summary>
    public WGCathedralChapelSite[] Chapels = Array.Empty<WGCathedralChapelSite>();

    /// <summary>Villages, graveyards, landing fields, the strange places and the scenes beside the roads.</summary>
    public readonly List<WGCathedralSite> Sites = new();

    /// <summary>The crypts' side rooms.</summary>
    public readonly List<WGCathedralSite> CryptSites = new();

    /// <summary>Everywhere the Convoy stands, once round the world, in the order it goes. Empty on a small world.</summary>
    public readonly List<WGConvoyStop> Convoy = new();

    /// <summary>Everything that is placed and not grown.</summary>
    public readonly List<WGCathedralFittingSite> Fittings = new();

    /// <summary>Every stair to the crypts.</summary>
    public readonly List<WGCathedralStair> WaysDown = new();

    /// <summary>The church's footprint, its door to the south.</summary>
    public Box2i Church;

    /// <summary>The middle of the round room under the crossing.</summary>
    public Vector2i RoundRoom;

    /// <summary>The road whose middle stretch is the same three times over, and one third of it; null on a small world.</summary>
    public (int Road, Vector2i Third)? LongRoad;

    /// <summary>The chapels' true bearings from the church: where the hand comes to rest.</summary>
    public float[] Bearings = Array.Empty<float>();
}
