using Content.Client._WG.Proteans.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>The Kept suit tab, after Augments: buying the kept harness and its plates.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGKeptSuitEditor _keptSuit = default!;

    private void InitializeKeptSuit()
    {
        _keptSuit = new WGKeptSuitEditor { HorizontalExpand = true, VerticalExpand = true };
        var tab = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children =
            {
                new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _keptSuit } },
            },
        };

        TabContainer.AddChild(tab);
        tab.SetPositionInParent(AugmentsTab.GetPositionInParent() + 1);
        TabContainer.SetTabTitle(tab, Loc.GetString("wg-kept-suit-tab"));

        _keptSuit.OnChanged += suit =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithKeptSuit(suit);
            SetDirty();
            _keptSuit.SetProfile(Profile);
        };

        // Confirming saves the profile, which buys and sells on the server; same checks as the Save button.
        _keptSuit.OnConfirm += () =>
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

    private void UpdateKeptSuit()
    {
        if (Profile != null)
            _keptSuit.SetProfile(Profile);
    }
}
