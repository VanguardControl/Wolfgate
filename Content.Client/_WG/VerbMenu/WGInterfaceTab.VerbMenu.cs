using Content.Client._WG.VerbMenu;
using Content.Client.Options.UI;
using Content.Shared._WG.VerbMenu;
using Robust.Shared.GameObjects;

namespace Content.Client._WG.Options.UI.Tabs;

// The settings of the right-click menu, and the button that opens the window for its quick buttons.
public sealed partial class WGInterfaceTab
{
    private void WgAddVerbMenuOptions()
    {
        var styles = new List<OptionDropDownCVar<bool>.ValueOption>
        {
            new(false, Loc.GetString("ui-options-wg-verb-menu-style-new")),
            new(true, Loc.GetString("ui-options-wg-verb-menu-style-classic")),
        };
        Control.AddOptionDropDown(WGVerbMenuCVars.Classic, VerbMenuStyleDropDown, styles).ImmediateValueChanged += _ => WgGreyVerbMenuOptions();
        Control.AddOptionCheckBox(WGVerbMenuCVars.Search, VerbMenuSearchCheckBox);
        Control.AddOptionCheckBox(WGVerbMenuCVars.QuickButtons, VerbMenuQuickCheckBox);
        Control.AddOptionCheckBox(WGVerbMenuCVars.Header, VerbMenuHeaderCheckBox);

        // Below the drop-down, so its value is there first when all are loaded or reset.
        Control.AddOption(new WgLoadedNotice(Control, WgGreyVerbMenuOptions));

        VerbMenuQuickButton.OnPressed += _ =>
        {
            if (WgVerbMenu() is { } verbs)
                verbs.OpenQuickWindow();
        };
    }

    /// <summary>Greys what the classic menu doesn't have.</summary>
    private void WgGreyVerbMenuOptions()
    {
        var classic = VerbMenuStyleDropDown.Button.SelectedMetadata is true;
        foreach (var box in new[] { VerbMenuSearchCheckBox, VerbMenuQuickCheckBox, VerbMenuHeaderCheckBox })
        {
            // The styles have no look for a disabled checkbox.
            box.Disabled = classic;
            box.Modulate = classic ? Color.White.WithAlpha(0.45f) : Color.White;
        }

        VerbMenuQuickButton.Disabled = classic || WgVerbMenu() == null;
    }

    /// <summary>The menu's system, or null in the main menu, where no systems run and no action is known.</summary>
    private static WGVerbMenuSystem? WgVerbMenu()
    {
        return IoCManager.Resolve<IEntitySystemManager>().TryGetEntitySystem<WGVerbMenuSystem>(out var verbs) ? verbs : null;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        WgGreyVerbMenuOptions();
        WgShowAdminOption();
    }

    /// <summary>Says when the options were loaded or reset, which raises no change. It holds no value of its own.</summary>
    private sealed class WgLoadedNotice(OptionsTabControlRow controller, Action loaded) : BaseOption(controller)
    {
        public override void LoadValue() => loaded();

        public override void ResetToDefault() => loaded();

        public override void SaveValue()
        {
        }

        public override bool IsModified() => false;

        public override bool IsModifiedFromDefault() => false;
    }
}
