using System.Numerics;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>Something on the Shard that looks different as it is and as it is sung. Each client draws whichever it sees.</summary>
[RegisterComponent]
public sealed partial class WGTwofoldComponent : Component
{
    /// <summary>Its sprite as it is sung; empty if it isn't there. A state ending in a star joins its neighbours like its own wall.</summary>
    [DataField]
    public List<PrototypeLayerData> Sung = new();

    /// <summary>It stays as it is, and one of what the song has is beside it, always the same one.</summary>
    [DataField]
    public bool Beside;

    /// <summary>The colour of its light as it is sung.</summary>
    [DataField]
    public Color? Light;
}

/// <summary>A tile of the ground as it is sung.</summary>
[DataDefinition]
public sealed partial class WGSungTile
{
    /// <summary>The texture, a row of variants 32 pixels wide.</summary>
    [DataField(required: true)]
    public ResPath Sprite;

    [DataField]
    public Color Color = Color.White;

    /// <summary>What of it hangs over a neighbour of another kind, any one of them; each is drawn hanging down.</summary>
    [DataField]
    public List<ResPath> Fringe = new();

    /// <summary>It hangs over nothing that has a fringe of its own: grass grows over a road, and not the other way round.</summary>
    [DataField]
    public bool Yields;

    /// <summary>What grows there.</summary>
    [DataField]
    public List<SpriteSpecifier.Rsi> Grows = new();

    /// <summary>The share of tiles on which it does.</summary>
    [DataField]
    public float Thick;
}

/// <summary>How the Shard's ground and its people look as they are sung.</summary>
[Prototype("wgCathedralSung")]
public sealed partial class WGCathedralSungPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<ProtoId<ContentTileDefinition>, WGSungTile> Tiles = new();

    /// <summary>The hair of those whose heads are shaved, any one of them in any one of the colours.</summary>
    [DataField]
    public List<SpriteSpecifier.Rsi> Hair = new();

    [DataField]
    public List<Color> HairColors = new();

    /// <summary>What everybody in a robe and hood wears, drawn over their body in the robe's place.</summary>
    [DataField]
    public List<List<PrototypeLayerData>> Outfits = new();

    /// <summary>What a beadle wears there instead.</summary>
    [DataField]
    public List<PrototypeLayerData> Steward = new();
}
