using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cleanup;

/// <summary>What is left of a body, with the gear it had on inside. Searching it drops the gear and leaves an item.</summary>
[RegisterComponent]
public sealed partial class WGRemainsComponent : Component
{
    public const string GearContainer = "wg-remains-gear";

    /// <summary>What it is once it has been searched.</summary>
    [DataField(required: true)]
    public EntProtoId Becomes;

    [DataField]
    public SoundSpecifier SearchSound = new SoundCollectionSpecifier("storageRustle");
}
