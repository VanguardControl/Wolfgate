using Content.Shared._WG.Proteans;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>The kept suit the character asks to own and owns; see <see cref="WGKeptSuit"/>.</summary>
    [DataField]
    public WGKeptSuit KeptSuit { get; set; } = new();

    /// <summary>Copy of this profile with the given kept suit.</summary>
    public HumanoidCharacterProfile WithKeptSuit(WGKeptSuit suit)
    {
        return new(this) { KeptSuit = suit.Clone() };
    }

    private void EnsureKeptSuitValid(IPrototypeManager proto)
    {
        KeptSuit = WGKeptSuitRules.Validate(KeptSuit, Species, proto);
    }
}
