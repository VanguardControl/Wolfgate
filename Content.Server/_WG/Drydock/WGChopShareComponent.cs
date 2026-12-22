namespace Content.Server._WG.Drydock;

/// <summary>What a hull that broke up, or a piece of it, may still claim of the whole ship's chop-shop pay.</summary>
[RegisterComponent]
public sealed partial class WGChopShareComponent : Component
{
    /// <summary>Share of the whole ship's pay. The shares of a ship's hull and pieces never add up to more than 1.</summary>
    [ViewVariables]
    public double Share = 1.0;

    /// <summary>What the whole ship was worth when this piece split off; null on the hull itself.</summary>
    [ViewVariables]
    public int? Value;

    /// <summary>The hull this piece came from, which gets its share back if the piece is lost; null on the hull itself.</summary>
    [ViewVariables]
    public EntityUid? Hull;
}
