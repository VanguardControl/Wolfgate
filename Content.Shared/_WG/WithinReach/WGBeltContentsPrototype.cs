using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WithinReach;

/// <summary>
/// What belongs in belts whose storage takes anything, for Take What Fits This Belt. A belt with a whitelist needs none.
/// </summary>
[Prototype("wgBeltContents")]
public sealed partial class WGBeltContentsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The belts this is for, with all that have one of them as a parent.</summary>
    [DataField(required: true)]
    public HashSet<EntProtoId> Belts = new();

    /// <summary>Things of any of these kinds belong in them.</summary>
    [DataField(required: true)]
    public WGItemKinds Kinds;

    /// <summary>Whether, after one of each, the belt is filled with more of the same.</summary>
    [DataField]
    public bool FillUp = true;
}
