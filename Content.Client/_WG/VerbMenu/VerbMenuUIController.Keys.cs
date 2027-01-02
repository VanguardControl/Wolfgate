using System.Linq;
using Content.Client.ContextMenu.UI;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using static Robust.Client.Input.Keyboard;

namespace Content.Client.Verbs.UI;

// The right-click menu's keys: Tab to search, arrows, Enter and Escape. They are taken before key bindings, and only while
// a menu is open. Every other key keeps doing what it does, so a player walks on until the search has the focus.
public sealed partial class VerbMenuUIController
{
    private static readonly BoundKeyFunction[] WgWalkKeys =
    {
        EngineKeyFunctions.MoveUp, EngineKeyFunctions.MoveDown, EngineKeyFunctions.MoveLeft, EngineKeyFunctions.MoveRight,
    };

    [Dependency] private IInputManager _wgInput = default!;

    private bool _wgListens;

    /// <summary>The row picked with the arrow keys.</summary>
    private ContextMenuElement? _wgSelected;

    /// <summary>The quick button picked with the arrow keys. Only one of the two is set.</summary>
    private int? _wgQuickSelected;

    private void WgStartKeys()
    {
        if (_wgListens)
            return;

        _wgListens = true;
        _wgInput.FirstChanceOnKeyEvent += WgOnKey;
    }

    private void WgStopKeys()
    {
        if (!_wgListens)
            return;

        _wgListens = false;
        _wgInput.FirstChanceOnKeyEvent -= WgOnKey;
    }

    private void WgOnKey(KeyEventArgs args, KeyEventType type)
    {
        if (type == KeyEventType.Up || args.Handled || args.Alt || args.Control || args.System)
            return;

        // Shift is held to walk or run, so it only matters where Shift with the key means something else.
        if (args.Shift && args.Key is (Key.Left or Key.Right or Key.Escape))
            return;

        if (WgPressKey(args.Key, type == KeyEventType.Repeat || args.IsRepeat))
            args.Handle();
    }

    /// <summary>Handles a key while the menu is open. False leaves it to its binding.</summary>
    /// <param name="repeat">Whether the key is being held down.</param>
    public bool WgPressKey(Key key, bool repeat = false)
    {
        if (_context.WgClassic || OpenMenu is not { Visible: true, Disposed: false })
            return false;

        var menu = WgActiveMenu();
        var search = WgSearchOf(menu);
        var focused = UIManager.KeyboardFocused;
        var searching = focused != null && WgIsSearch(focused);

        // Somebody is typing somewhere else, such as in the chat.
        if (focused != null && !searching)
            return false;

        // Holding Enter must not go on to confirm what it opened.
        if (repeat && key is (Key.Return or Key.NumpadEnter))
            return true;

        // Left and Right go along the quick buttons once the arrows are on them.
        if (_wgQuickSelected is { } quick && menu == OpenMenu)
        {
            if (key is (Key.Left or Key.Right) && (searching || !WgIsWalkKey(key)))
            {
                WgStepQuick(quick, key == Key.Right ? 1 : -1);
                return true;
            }

            if (key is (Key.Return or Key.NumpadEnter) && _wgTop is { Disposed: false } top)
            {
                WgPressQuick(top.Quick[quick]);
                return true;
            }
        }

        switch (key)
        {
            case Key.Tab:
                if (search == null)
                    return false;
                if (focused == search)
                    WgSelectNext(menu, 1);
                else
                    search.GrabKeyboardFocus();
                return true;

            case Key.Down:
            case Key.Up:
                if (!searching && WgIsWalkKey(key))
                    return false;
                WgSelectNext(menu, key == Key.Down ? 1 : -1);
                return true;

            case Key.Right:
                if (searching && search?.Text.Length > 0 || !searching && WgIsWalkKey(key))
                    return false;
                if (_wgSelected is not { Disposed: false, HasSubMenu: true } opener)
                    return false;
                WgOpenSelected(opener);
                return true;

            case Key.Left:
                if (searching && search?.Text.Length > 0 || !searching && WgIsWalkKey(key))
                    return false;
                if (menu == OpenMenu || menu.ParentElement is not { ParentMenu: { } above } parent)
                    return false;
                _context.CloseSubMenus(above);
                WgSelect(above, parent);
                return true;

            case Key.Return:
            case Key.NumpadEnter:
                if (_wgSelected is not { Disposed: false } selected || selected.ParentMenu != menu)
                    return searching || menu != OpenMenu;
                WgPressSelected(selected);
                return true;

            case Key.Escape:
                // Without the search it is the engine that closes the menu.
                if (_wgEditing != null)
                {
                    WgEdit(null);
                    return true;
                }

                if (!searching)
                    return false;
                if (search is { Text.Length: > 0 })
                    search.SetText(string.Empty, true);
                else
                    _context.Close();
                return true;
        }

        return false;
    }

    /// <summary>The submenu that is open furthest, or the menu itself.</summary>
    private ContextMenuPopup WgActiveMenu()
    {
        if (!_context.Menus.TryPeek(out var top))
            return OpenMenu!;

        for (var menu = top; menu != null; menu = menu.ParentElement?.ParentMenu)
        {
            if (menu == OpenMenu)
                return top;
        }

        return OpenMenu!;
    }

    private bool WgIsWalkKey(Key key)
    {
        foreach (var function in WgWalkKeys)
        {
            foreach (var binding in _wgInput.GetKeyBindings(function))
            {
                if (binding.BaseKey == key)
                    return true;
            }
        }

        return false;
    }

    private void WgSelect(ContextMenuPopup menu, ContextMenuElement? element)
    {
        if (_wgSelected != null)
            _wgSelected.KeySelected = false;
        if (_wgQuickSelected != null)
        {
            _wgQuickSelected = null;
            _wgTop?.SetKeyed(null);
        }

        _wgSelected = element;
        if (element == null)
            return;

        element.KeySelected = true;
        menu.ScrollTo(element);
    }

    private void WgSelectQuick(ContextMenuPopup menu, int slot)
    {
        WgSelect(menu, null);
        _wgQuickSelected = slot;
        _wgTop?.SetKeyed(slot);
    }

    private void WgStepQuick(int slot, int step)
    {
        if (OpenMenu is not { } menu || WgQuickCount(menu) is not (> 0 and var count))
            return;

        WgSelectQuick(menu, (slot + step + count) % count);
    }

    /// <summary>How many quick buttons stand above a menu's rows, greyed ones included: their tooltip says why they are.</summary>
    private int WgQuickCount(ContextMenuPopup menu)
    {
        return menu == OpenMenu && !menu.ShowsResults && _context.WgParts.Quick && _wgTop is { Disposed: false } top
            ? top.Quick.Count(button => button.Visible)
            : 0;
    }

    /// <summary>Picks the next row that can be pressed, down (1) or up (-1), round the ends by way of the quick buttons.</summary>
    private void WgSelectNext(ContextMenuPopup menu, int step)
    {
        var rows = menu.ActiveBody.Children.OfType<ContextMenuElement>().Where(row => row.Visible && !row.Disabled).ToList();
        var at = _wgSelected == null ? -1 : rows.IndexOf(_wgSelected);
        var next = at < 0 ? step > 0 ? 0 : rows.Count - 1 : at + step;
        if ((next < 0 || next >= rows.Count) && (at >= 0 || _wgQuickSelected == null) && WgQuickCount(menu) > 0)
        {
            WgSelectQuick(menu, 0);
            return;
        }

        WgSelect(menu, rows.Count == 0 ? null : rows[(next + rows.Count) % rows.Count]);
    }

    private void WgPressSelected(ContextMenuElement element)
    {
        OnKeyBindDown(element, new GUIBoundKeyEventArgs(EngineKeyFunctions.Use, BoundKeyState.Down, default, false, default, default));

        // It opened a submenu, or one that asks: go on in there. An action that ran has closed the menu.
        if (OpenMenu != null)
            WgEnterSubMenu(element);
    }

    private void WgOpenSelected(ContextMenuElement element)
    {
        _context.OpenSubMenu(element);
        WgEnterSubMenu(element);
    }

    /// <summary>
    /// Picks the first row of a submenu that was just opened. Not the one that confirms: that takes an arrow key first, so
    /// a second quick Enter doesn't do it.
    /// </summary>
    private void WgEnterSubMenu(ContextMenuElement element)
    {
        if (element.Disposed || element.MadeSubMenu is not { Visible: true } menu)
            return;

        // The pointer may have just left the row this belongs to, or rest on another one.
        _context.WgCancelTimers();
        WgSelect(menu, null);
        if (!menu.MenuBody.Children.Any(row => row is ConfirmationMenuElement))
            WgSelectNext(menu, 1);
    }
}
