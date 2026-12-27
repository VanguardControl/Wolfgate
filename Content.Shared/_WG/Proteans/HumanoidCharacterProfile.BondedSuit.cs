using Content.Shared._WG.Proteans;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The bonded suit the character asks to own and owns; see <see cref="WGBondedSuit"/>.</summary>
    [DataField]
    public WGBondedSuit BondedSuit { get; set; } = new();

    /// <summary>Copy of this profile with the given bonded suit.</summary>
    public HumanoidCharacterProfile WithBondedSuit(WGBondedSuit suit)
    {
        return new(this) { BondedSuit = suit.Clone() };
    }

    private void EnsureBondedSuitValid(IPrototypeManager proto)
    {
        BondedSuit = WGBondedSuitRules.Validate(BondedSuit, Species, proto);
    }
}
