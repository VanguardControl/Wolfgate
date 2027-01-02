using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>A sensor tile, which lights in a pool round an Esper. Its ID is the tile's, so a new one needs no code.</summary>
[Prototype("wgLivingTile")]
public sealed partial class WGLivingTilePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Masks in the floor's response sheet, from the faintest answer to the one underfoot. One is enough.
    /// </summary>
    [DataField(required: true)]
    public List<string> States = new();

    /// <summary>How strongly it lights what stands on it.</summary>
    [DataField]
    public float Shed = 0.6f;
}
