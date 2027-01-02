namespace Content.Shared._WG.BitmaskWalls;

/// <summary>A second layer on a bitmask wall, such as a window's panes, with a few variants for each set of joined sides.</summary>
[RegisterComponent]
public sealed partial class WGSmoothLayerComponent : Component
{
    /// <summary>The layer's name in the sprite.</summary>
    [DataField]
    public string Layer = "panes";

    /// <summary>What its states begin with. The rest is which of the variants it is, a dash, and the sides: "panes2-12".</summary>
    [DataField(required: true)]
    public string Base = string.Empty;

    [DataField]
    public int Variants = 1;

    /// <summary>The end of its state as it stands.</summary>
    [ViewVariables]
    public string Joins = "0-0";
}
