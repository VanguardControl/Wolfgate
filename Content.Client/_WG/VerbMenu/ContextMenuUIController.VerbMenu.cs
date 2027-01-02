using System.Linq;
using Content.Client._WG.VerbMenu;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.ContextMenu.UI;

public sealed partial class ContextMenuUIController
{
    [Dependency] private IConfigurationManager _wgConfig = default!;

    /// <summary>The settings the open menu was opened with.</summary>
    public WGVerbMenuParts WgParts { get; private set; } = new(false, true, true, true);

    /// <summary>Whether the open menu is the one from before the VerbMenu module.</summary>
    public bool WgClassic => WgParts.Classic;

    /// <summary>
    /// When rows added now start to take presses, in real time. Set while late rows are added, so none misses it; zero
    /// otherwise, which is at once.
    /// </summary>
    public TimeSpan WgNewRowsReadyAt;

    /// <summary>Calls off what the pointer has started: a submenu that is about to open, or to close.</summary>
    public void WgCancelTimers()
    {
        CancelOpen?.Cancel();
        CancelClose?.Cancel();
    }

    /// <summary>Puts the root menu into the OS window the mouse is in and reads the settings, before it is opened.</summary>
    /// <param name="plain">Whether to show the classic menu whatever the settings say, for a few actions put in by code.</param>
    public void WgPlaceRootMenu(bool plain = false)
    {
        // A list of things can still be open in it.
        if (RootMenu.Visible)
            Close();

        var parts = WGVerbMenuParts.Read(_wgConfig);
        WgParts = parts with { Classic = parts.Classic || plain };
        WgMoveTo(RootMenu, UIManager.GetRootForMouse());
    }

    /// <summary>Moves a closed menu to another OS window. Without room for pop-ups there, it goes to the main one.</summary>
    private void WgMoveTo(ContextMenuPopup menu, UIRoot? root)
    {
        // Not every popped-out window has a modal root, and asking one that hasn't for it throws.
        var modals = root?.Children.OfType<PopupContainer>().FirstOrDefault() ?? UIManager.ModalRoot;
        if (menu.Parent == modals)
            return;

        menu.Orphan();
        modals.AddChild(menu);
    }

    /// <summary>
    /// Keeps a submenu open while the pointer is on this control in it. Only entering a row did that, so a submenu closed
    /// under a pointer that went to its search field.
    /// </summary>
    public void WgKeepOpenFrom(Control control)
    {
        control.OnMouseEntered += _ =>
        {
            if (WgClassic)
                return;

            for (var parent = control.Parent; parent != null; parent = parent.Parent)
            {
                if (parent is not ContextMenuPopup menu)
                    continue;

                if (Menus.TryPeek(out var top) && top == menu)
                    CancelClose?.Cancel();
                return;
            }
        };
    }

    /// <summary>Adds an element to one of a menu's lists, at an index or at the end.</summary>
    public void WgAddElement(ContextMenuPopup menu, GridContainer body, ContextMenuElement element, int? index = null)
    {
        element.OnMouseEntered += _ => OnMouseEntered(element);
        element.OnMouseExited += _ => OnMouseExited(element);
        element.OnKeyBindDown += args => OnKeyBindDown(element, args);
        element.ParentMenu = menu;
        element.WgReadyAt = WgNewRowsReadyAt;
        element.WgSetLayout(WgClassic);
        body.AddChild(element);
        if (index is { } position && position < body.ChildCount - 1)
            element.SetPositionInParent(position);

        menu.InvalidateMeasure();
    }
}
