using Content.Shared._NF.Bank;
using Content.Shared._WG.AugmentInsurance;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Augments.UI;

public sealed partial class WGAugmentEditor
{
    private static readonly ProtoId<TraitPrototype> IronmanTrait = "Ironman";

    /// <summary>Raised when the player chooses whether to insure their augments.</summary>
    public event Action<bool>? OnInsuranceChanged;

    private readonly CheckBox _insure = new();
    private RichTextLabel _insureNote = default!;
    private BoxContainer _insureBlock = default!;

    /// <summary>Whether the choice was changed since the last confirm, which confirming then saves.</summary>
    private bool _insureTouched;

    /// <summary>The box that insures the character's augments, over what it costs and pays.</summary>
    private Control InsuranceBlock()
    {
        _insure.Text = Loc.GetString("wg-augment-insurance-toggle");
        _insure.OnToggled += args =>
        {
            _insureTouched = true;
            OnInsuranceChanged?.Invoke(args.Pressed);
        };
        _insureNote = _theme.Wrapped(string.Empty, _theme.Muted);
        _insureBlock = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { _insure, _insureNote },
        };
        return _insureBlock;
    }

    private void UpdateInsurance(HumanoidCharacterProfile profile)
    {
        var (fee, payout) = WGAugmentInsuranceRules.Quote(profile,
            _proto,
            _cfg.GetCVar(WGAugmentInsuranceCVars.Fee),
            _cfg.GetCVar(WGAugmentInsuranceCVars.Payout));
        var frozen = profile.TraitPreferences.Contains(IronmanTrait);
        _insureBlock.Visible = payout > 0;
        _insure.Pressed = profile.AugmentInsurance && !frozen;
        _insure.Disabled = frozen;
        _insureNote.SetMessage(frozen
            ? Loc.GetString("wg-augment-insurance-ironman")
            : Loc.GetString("wg-augment-insurance-note",
                ("fee", BankSystemExtensions.ToSpesoString(fee)),
                ("payout", BankSystemExtensions.ToSpesoString(payout))), _theme.Muted);
    }
}
