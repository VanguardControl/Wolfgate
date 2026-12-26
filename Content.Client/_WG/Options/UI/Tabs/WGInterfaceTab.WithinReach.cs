using Content.Client.Administration.Managers;
using Content.Client.Options.UI;
using Content.Shared._WG.WithinReach;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Within Reach window's settings in the Wolfgate Interface tab.</summary>
public sealed partial class WGInterfaceTab
{
    private void WgAddWithinReachOptions()
    {
        Control.AddOptionDropDown(
            WGWithinReachCVars.Where,
            WithinReachWhereDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGReachWhere.AboveHands, Loc.GetString("ui-options-wg-within-reach-where-hands")),
                new((int) WGReachWhere.Pointer, Loc.GetString("ui-options-wg-within-reach-where-pointer")),
                new((int) WGReachWhere.Drawer, Loc.GetString("ui-options-wg-within-reach-where-drawer")),
            });
        Control.AddOptionSlider(
            WGWithinReachCVars.Threshold,
            WithinReachThresholdSlider,
            WGWithinReachCVars.Always,
            WGWithinReachCVars.Never,
            (_, value) => value switch
            {
                <= WGWithinReachCVars.Always => Loc.GetString("ui-options-wg-within-reach-threshold-always"),
                >= WGWithinReachCVars.Never => Loc.GetString("ui-options-wg-within-reach-threshold-never"),
                _ => Loc.GetString("ui-options-wg-within-reach-threshold-value", ("count", value)),
            });
        Control.AddOptionDropDown(
            WGWithinReachCVars.View,
            WithinReachViewDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGReachView.ByPlace, Loc.GetString("ui-options-wg-within-reach-view-by-place")),
                new((int) WGReachView.List, Loc.GetString("ui-options-wg-within-reach-view-list")),
                new((int) WGReachView.Tiles, Loc.GetString("ui-options-wg-within-reach-view-tiles")),
            });
        Control.AddOptionCheckBox(WGWithinReachCVars.CountTab, WithinReachTabCheckBox);
        Control.AddOptionCheckBox(WGWithinReachCVars.ForAdmins, WithinReachAdminCheckBox);
        WgShowAdminOption();
    }

    /// <summary>The menu is kept while the player comes to have admin rights or loses them, so this is asked at each opening.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        WgShowAdminOption();
    }

    private void WgShowAdminOption()
    {
        WithinReachAdminCheckBox.Visible = IoCManager.Resolve<IClientAdminManager>() is ClientAdminManager { WgHasRights: true };
    }
}
