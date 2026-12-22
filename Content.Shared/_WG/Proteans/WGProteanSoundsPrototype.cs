using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>The moments of a Protean's life that make a sound.</summary>
public enum WGProteanSound : byte
{
    Collapse,
    Rebuild,
    Absorb,
    Reclaim,
    Plates,
    Puddle,
    Gather,
    Seep,
    Shape,
    MimicBreak,
    Wear,
    Leave,
    Control,
    Knit,
    Draw,
    ShotHeavy,
    ShotSpray,
    ShotSteady,
    ShotCaustic,
    ShotCharged,
    Whip,
    Decoy,
    Cell,
    Fetch,
    PetSplit,
    PetEnd,
    Plug,
    Chew,
}

/// <summary>Every sound a Protean makes, in one place so they can be balanced against each other.</summary>
[Prototype("wgProteanSounds")]
public sealed partial class WGProteanSoundsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<WGProteanSound, SoundSpecifier> Sounds = new();
}
