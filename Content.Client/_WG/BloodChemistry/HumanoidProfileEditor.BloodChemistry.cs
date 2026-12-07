using Content.Client._WG.BloodChemistry;
using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Blood chemistry dropdown in the Body card, for organic characters whose species may change it.</summary>
public sealed partial class HumanoidProfileEditor
{
    private BloodChemistryPicker _bloodChemistryPicker = default!;

    private void InitializeBloodChemistry()
    {
        _bloodChemistryPicker = new BloodChemistryPicker();
        _bloodChemistryPicker.OnChemistryChanged += SetBloodChemistry;
        BloodChemistryContainer.AddChild(_bloodChemistryPicker);
    }

    /// <summary>
    /// Shows the picker when the species, biotype and traits allow a pick, else hides it and clears the pick. Called
    /// whenever any of them changes.
    /// </summary>
    private void UpdateBloodChemistry()
    {
        if (Profile == null)
        {
            BloodChemistryContainer.Visible = false;
            return;
        }

        var native = WGBloodChemistryRules.Native(_prototypeManager, Profile.Species);
        var offered = Profile.CanPickBloodChemistry(_prototypeManager)
            ? WGBloodChemistryRules.Offered(_prototypeManager, Profile.Species)
            : new List<WGBloodChemistryPrototype>();

        var pick = native == null || offered.Count == 0
            ? null
            : WGBloodChemistryRules.Validate(_prototypeManager, Profile.BloodChemistry, Profile.Species);
        if (pick != Profile.BloodChemistry)
        {
            Profile = Profile.WithBloodChemistry(pick);
            SetDirty();
        }

        if (native == null || offered.Count == 0)
        {
            BloodChemistryContainer.Visible = false;
            return;
        }

        BloodChemistryContainer.Visible = true;
        _bloodChemistryPicker.SetChemistries(native, offered, pick);
    }

    private void SetBloodChemistry(ProtoId<WGBloodChemistryPrototype>? chemistry)
    {
        if (Profile == null || Profile.BloodChemistry == chemistry)
            return;

        Profile = Profile.WithBloodChemistry(chemistry);
        SetDirty();
    }
}
