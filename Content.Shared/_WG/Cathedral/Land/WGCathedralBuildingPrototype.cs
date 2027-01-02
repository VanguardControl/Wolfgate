using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>One of the Shard's buildings: a map for each storey round the same tile 0, 0, door to the south.</summary>
[Prototype("wgCathedralBuilding")]
public sealed partial class WGCathedralBuildingPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>How many tiles its box is across and deep, tile 0, 0 in the middle.</summary>
    [DataField(required: true)]
    public Vector2i Size;

    /// <summary>Its maps, from the ground up. A roof is a storey like any other.</summary>
    [DataField(required: true)]
    public List<ResPath> Storeys = new();

    /// <summary>The room under its stair, drawn round the foot of the stair with its way out to the south. Keep the tiles by the stair empty.</summary>
    [DataField]
    public ProtoId<WGCathedralBuildingPrototype>? Under;

    /// <summary>What the ground is inside its box where its map leaves it bare.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? Ground;

    /// <summary>Whether it may be turned, so that its door is toward the road.</summary>
    [DataField]
    public bool Turns = true;

    /// <summary>Boxes of tiles that are clear, both ends in them: where the faithful walk in it.</summary>
    [DataField]
    public List<Box2i> Walks = new();

    /// <summary>Where a way of theirs ends: by a bed, at the foot of a grave, or before whatever a scene has to be looked at.</summary>
    [DataField]
    public List<Vector2i> Homes = new();

    /// <summary>Its stair to the crypts.</summary>
    [DataField]
    public Vector2i? Stair;

    /// <summary>The step from the stair to the tile it comes out on.</summary>
    [DataField]
    public Vector2i StairOut = Vector2i.Down;
}
