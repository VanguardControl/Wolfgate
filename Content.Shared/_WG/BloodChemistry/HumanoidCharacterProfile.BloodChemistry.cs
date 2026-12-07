using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Blood chemistry picked in the creator; null keeps the species' own.</summary>
    [DataField]
    public ProtoId<WGBloodChemistryPrototype>? BloodChemistry { get; set; }

    /// <summary>Copy of this profile with the given blood chemistry.</summary>
    public HumanoidCharacterProfile WithBloodChemistry(ProtoId<WGBloodChemistryPrototype>? chemistry)
    {
        return new(this) { BloodChemistry = chemistry };
    }
}
