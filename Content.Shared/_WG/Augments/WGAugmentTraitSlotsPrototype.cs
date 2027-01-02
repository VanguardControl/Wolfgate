using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>
/// What a trait has to do with augments. A character can't take augments in the body slots it puts its own parts in, as it
/// would replace them when it spawns. The id is the trait's.
/// </summary>
[Prototype("wgAugmentTraitSlots")]
public sealed partial class WGAugmentTraitSlotsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The trait installs cyberware incompatible with genetic adaptations.</summary>
    [DataField] public bool Cybernetic;

    /// <summary>The trait is an augment itself, in no slot of the Augments tab.</summary>
    [DataField] public bool Implant;

    /// <summary>The trait leaves every augment its character has dormant. The creator warns whoever picks both.</summary>
    [DataField] public bool Dormant;

    [DataField]
    public List<WGAugmentSlot> Slots = new();
}
