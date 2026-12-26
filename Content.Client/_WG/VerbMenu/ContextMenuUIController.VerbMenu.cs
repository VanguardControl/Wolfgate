using System.Linq;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.ContextMenu.UI;

public sealed partial class ContextMenuUIController
{
    /// <summary>Puts the root menu into the OS window the mouse is in, before it is opened.</summary>
    public void WgPlaceRootMenu()
    {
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

    /// <summary>Adds an element to one of a menu's lists, at an index or at the end.</summary>
    public void WgAddElement(ContextMenuPopup menu, GridContainer body, ContextMenuElement element, int? index = null)
    {
        element.OnMouseEntered += _ => OnMouseEntered(element);
        element.OnMouseExited += _ => OnMouseExited(element);
        element.OnKeyBindDown += args => OnKeyBindDown(element, args);
        element.ParentMenu = menu;
        body.AddChild(element);
        if (index is { } position && position < body.ChildCount - 1)
            element.SetPositionInParent(position);

        menu.InvalidateMeasure();
    }
}
