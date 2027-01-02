namespace Content.Shared._WG.ClothingLayer;

/// <summary>
/// Clothing with a part that draws over another layer while the rest stays at its slot's place, such as a lamp on a
/// backpack that covers the helmet from behind. Every worn state with a <c>&lt;state&gt;&lt;suffix&gt;</c> partner in
/// its RSI gets that partner drawn there; the partner is left blank in the directions where nothing moves.
/// </summary>
[RegisterComponent]
public sealed partial class WGClothingFrontLayerComponent : Component
{
    /// <summary>
    /// The wearer's sprite layer the part draws above: a slot name such as <c>head</c>, or an enum reference.
    /// </summary>
    [DataField]
    public string Layer = "head";

    /// <summary>What a state's front part adds to its name.</summary>
    [DataField]
    public string Suffix = "-front";
}
