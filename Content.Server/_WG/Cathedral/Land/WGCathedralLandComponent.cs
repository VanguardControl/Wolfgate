using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>On the Shard's ground: what each cell of its plan is made of, and the plan once it is drawn.</summary>
[RegisterComponent, Access(typeof(WGCathedralLandSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralLandComponent : Component
{
    /// <summary>Draws the same land every time, with the same growing on it; null for a new one each round.</summary>
    [DataField(readOnly: true), Access(Other = AccessPermissions.ReadWriteExecute)]
    public int? Seed;

    /// <summary>The tile each cell is laid with. The biome grows the rest on it.</summary>
    [DataField]
    public Dictionary<WGCathedralCell, ProtoId<ContentTileDefinition>> Tiles = new();

    /// <summary>What stands on a cell of the crypts. Placed and not grown: that level's ground is unloaded behind people.</summary>
    [DataField]
    public Dictionary<WGCathedralCell, EntProtoId> Crypts = new();

    /// <summary>What each fitting is.</summary>
    [DataField]
    public Dictionary<WGCathedralFitting, EntProtoId> Fittings = new();

    /// <summary>The stair to the crypts.</summary>
    [DataField]
    public EntProtoId Stairs = "WGCathedralCryptStairs";

    /// <summary>The church.</summary>
    [DataField]
    public ProtoId<WGCathedralBuildingPrototype> Church = "WGCathedralChurch";

    /// <summary>Each chapel.</summary>
    [DataField]
    public Dictionary<WGCathedralChapelKind, ProtoId<WGCathedralBuildingPrototype>> Chapels = new();

    /// <summary>The maps of the plan's other places, of each kind the ones to choose from.</summary>
    [DataField]
    public Dictionary<WGCathedralSiteKind, List<ProtoId<WGCathedralBuildingPrototype>>> Places = new();

    /// <summary>Tiles beyond the plan's own that are open to the sky's air: the buildings' floors.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> OpenTiles = new();

    /// <summary>It is being made, or was. A server that grows its worlds as people walk them never begins.</summary>
    [ViewVariables]
    public bool Begun;

    /// <summary>The plan; null until it is drawn.</summary>
    [ViewVariables]
    public WGCathedralPlan? Plan;

    /// <summary>The ground tile the plan's middle lies on.</summary>
    [ViewVariables]
    public Vector2i Origin;

    /// <summary>Every marked place of every building, by storey and then as its map is read.</summary>
    [ViewVariables]
    public readonly List<WGCathedralPost> Posts = new();

    /// <summary>The grids the upper floors stand on, by layer.</summary>
    [ViewVariables]
    public readonly Dictionary<int, EntityUid> Decks = new();

    /// <summary>The level under the ground.</summary>
    [ViewVariables]
    public EntityUid? Below;

    /// <summary>Everything the plan has is in its place, and so is everybody.</summary>
    [ViewVariables]
    public bool Built;
}

/// <summary>Raised broadcast once the Shard's land and buildings all stand. Whoever has much to do then gives it to <see cref="WGCathedralChoreSystem"/>.</summary>
[ByRefEvent]
public readonly record struct WGCathedralBuiltEvent(Entity<WGCathedralLandComponent> Ground);
