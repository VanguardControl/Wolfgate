namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Whether the character pays to insure its augments each time it starts a round.</summary>
    [DataField]
    public bool AugmentInsurance { get; set; }

    /// <summary>Copy of this profile that does or doesn't insure its augments.</summary>
    public HumanoidCharacterProfile WithAugmentInsurance(bool insured)
    {
        return new(this) { AugmentInsurance = insured };
    }
}
