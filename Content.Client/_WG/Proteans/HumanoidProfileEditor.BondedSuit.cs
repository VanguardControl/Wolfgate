using Content.Client._WG.Proteans;
using Content.Client._WG.Proteans.UI;
using Content.Shared._WG.Proteans;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>
/// The Bonded suit tab, after Augments: buying the bonded harness and its plates. One save pays for both tabs, so each shows
/// what the other adds to the bill.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private WGBondedSuitEditor _bondedSuit = default!;

    private void InitializeBondedSuit()
    {
        _bondedSuit = new WGBondedSuitEditor { HorizontalExpand = true, VerticalExpand = true };
        var tab = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children =
            {
                new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _bondedSuit } },
            },
        };

        TabContainer.AddChild(tab);
        tab.SetPositionInParent(AugmentsTab.GetPositionInParent() + 1);
        TabContainer.SetTabTitle(tab, Loc.GetString("wg-bonded-suit-tab"));

        _bondedSuit.OnChanged += suit =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithBondedSuit(suit);
            SetDirty();
            UpdateBondedSuit();
        };
        _bondedSuit.OnInRoundChanged += UpdateBondedSuit;

        // Confirming saves the profile, which buys and sells on the server; same checks as the Save button.
        _bondedSuit.OnConfirm += () =>
        {
            if (Profile == null)
                return;

            if (AnatomyClearedOnSave())
            {
                OpenAnatomySaveConfirm(() => Save?.Invoke());
                return;
            }

            GenitalEditor.ResetPreview();
            Save?.Invoke();
        };
    }

    /// <summary>Shows the profile's suit, and both tabs' shares of the bill on each of them.</summary>
    private void UpdateBondedSuit()
    {
        if (Profile == null)
            return;

        var inRound = _entManager.TrySystem(out WGBondedSuitInRoundSystem? rounds) && rounds.InRound(CharacterSlot);
        var bill = WGBondedSuitRules.CreatorBill(Profile, _prototypeManager, inRound);
        _bondedSuit.SetProfile(Profile, bill, inRound);
        AugmentEditor.SetSuitBill(bill);
    }
}
