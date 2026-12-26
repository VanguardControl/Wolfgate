using Content.Client._WG.VerbMenu;
using Robust.Shared.GameObjects;

namespace Content.Client._WG.Options.UI.Tabs;

// The button that opens the window for the right-click menu's quick buttons.
public sealed partial class WGInterfaceTab
{
    private void WgAddVerbMenuOptions()
    {
        VerbMenuQuickButton.OnPressed += _ =>
        {
            if (WgVerbMenu() is { } verbs)
                verbs.OpenQuickWindow();
        };
    }

    /// <summary>The menu's system, or null in the main menu, where no systems run and no action is known.</summary>
    private static WGVerbMenuSystem? WgVerbMenu()
    {
        return IoCManager.Resolve<IEntitySystemManager>().TryGetEntitySystem<WGVerbMenuSystem>(out var verbs) ? verbs : null;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        VerbMenuQuickButton.Disabled = WgVerbMenu() == null;
        WgShowAdminOption();
    }
}
