using System.Numerics;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client._WG.WithinReach.UI;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.Shared._WG.WithinReach;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach;

// Where the window and its tab stand on the screen.
public sealed partial class WGWithinReachUIController
{
    private readonly List<UIBox2> _hud = new();
    private readonly List<UIBox2> _storages = new();
    private readonly List<UIBox2> _floating = new();
    private WGReachTab? _tab;
    private bool _pinned;

    /// <summary>Where the window is: the setting, or above the hands after its pin was pressed.</summary>
    public WGReachWhere Where => _pinned ? WGReachWhere.AboveHands : (WGReachWhere) _cfg.GetCVar(WGWithinReachCVars.Where);

    /// <summary>Whether the tab with the count is on the screen.</summary>
    public bool ShowsTab => _tab is { Parent: not null };

    private void ShowWindow(WGWithinReachWindow window)
    {
        Float(window);
        window.PlacedAt = null;
        PlaceWindow(window);

        // Beside the pointer once, as it opens. It stays there then, or where the player drags it.
        if (Where == WGReachWhere.Pointer)
        {
            var box = WGReachLayout.Pointer(UIManager.MousePositionScaled.Position, UIManager.WindowRoot.Size);
            PlaceAt(window, box);
        }

        // Escape closes the window used last.
        _recent.SetMostRecentlyInteractedWindow(window);
    }

    /// <summary>Puts the window where it belongs, and fits it to the room there is. Runs each frame while it is open.</summary>
    private void PlaceWindow(WGWithinReachWindow window)
    {
        var where = Where;
        window.Movable = where == WGReachWhere.Pointer;
        window.Pin.Visible = where == WGReachWhere.Pointer;
        switch (where)
        {
            case WGReachWhere.Pointer:
                KeepOnScreen(window);
                return;

            case WGReachWhere.Drawer:
                if (MayMove(window))
                    PlaceDrawer(window);
                break;

            default:
                if (MayMove(window))
                    PlaceTray(window);
                break;
        }

        KeepBelowBags(window);
    }

    /// <summary>Whether the window may change its place: not under the pointer, unless it isn't whole on the screen.</summary>
    private bool MayMove(WGWithinReachWindow window)
    {
        if (window.PlacedAt is not { } box || !WGReachLayout.OnScreen(box.TopLeft, box.Size, UIManager.WindowRoot.Size).EqualsApprox(box.TopLeft))
            return true;

        for (var control = UIManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == window)
                return false;
        }

        return true;
    }

    /// <summary>Puts the window under the storage windows it covers, which is only when there was no free place.</summary>
    private void KeepBelowBags(WGWithinReachWindow window)
    {
        if (window.PlacedAt is not { } box)
            return;

        foreach (var child in UIManager.WindowRoot.Children)
        {
            // In order from the back, so the first is the lowest.
            if (child == window)
                return;

            if (child is not StorageWindow { Visible: true } || !WGReachLayout.Overlap(box, RectOf(child)))
                continue;

            window.SetPositionInParent(child.GetPositionInParent());
            return;
        }
    }

    /// <summary>
    /// Over the hands and the storage windows there. The window floats and isn't put into the hotbar: what stands in there
    /// takes its height from the storage windows, which then hang down over it.
    /// </summary>
    private void PlaceTray(WGWithinReachWindow window)
    {
        // Without a hotbar, as on a screen that is being swapped, the window waits at the bottom of the screen.
        if (!FindScreen(out var area, out var hands))
        {
            area = UIBox2.FromDimensions(Vector2.Zero, UIManager.WindowRoot.Size);
            hands = area.Bottom - 90;
        }

        PlaceAt(window, WGReachLayout.Tray(area, hands, _storages, _floating, _hud));
    }

    private void PlaceDrawer(WGWithinReachWindow window)
    {
        if (FindScreen(out var area, out _))
            _hud.Add(UIManager.GetActiveUIWidgetOrNull<HotbarGui>()!.HandContainer.Parent!.GlobalRect);
        else
            area = UIBox2.FromDimensions(Vector2.Zero, UIManager.WindowRoot.Size);

        _hud.AddRange(_storages);
        _hud.AddRange(_floating);
        PlaceAt(window, WGReachLayout.Drawer(area, _hud));
    }

    /// <summary>
    /// Looks up what is on the screen: the part of it with the hands, the hands' upper edge, the storage windows on them
    /// and the rest of the HUD. False without hands on the screen.
    /// </summary>
    private bool FindScreen(out UIBox2 area, out float hands)
    {
        _hud.Clear();
        _storages.Clear();
        _floating.Clear();
        area = default;
        hands = 0f;
        if (UIManager.GetActiveUIWidgetOrNull<HotbarGui>() is not { VisibleInTree: true, HandContainer.Parent: { } row } hotbar)
            return false;

        area = AreaOf(hotbar);
        hands = row.GlobalPosition.Y;
        FindHud(area);
        AddStorages(hotbar.SingleStorageContainer);
        AddStorages(hotbar.LeftStorageContainer);
        AddStorages(hotbar.RightStorageContainer);

        // With docking off, as it is by default, bags open as windows wherever the player had them last.
        foreach (var child in UIManager.WindowRoot.Children)
        {
            if (child is StorageWindow { Visible: true })
                _floating.Add(RectOf(child));
        }

        return true;
    }

    private void AddStorages(Control container)
    {
        foreach (var storage in container.Children)
        {
            var box = RectOf(storage);
            if (storage.Visible && box.Height > 1)
                _storages.Add(box);
        }
    }

    /// <summary>Where a control is drawn. One that got less room than it asks for is drawn at its own size all the same.</summary>
    private static UIBox2 RectOf(Control control)
    {
        return UIBox2.FromDimensions(control.GlobalPosition, Vector2.Max(control.Size, control.DesiredSize));
    }

    /// <summary>
    /// Puts the window at a place on the screen. Set outright, as the engine's own way moves it from where it was laid out
    /// last, and that can be a place it no longer has.
    /// </summary>
    private static void PlaceAt(WGWithinReachWindow window, UIBox2 box)
    {
        if (!window.SetSize.EqualsApprox(box.Size))
        {
            window.SetSize = box.Size;
            window.SetCompact(WGReachLayout.IsCompact(box.Size));
        }

        if (window.PlacedAt is { } last && last.TopLeft.EqualsApprox(box.TopLeft) && last.Size.EqualsApprox(box.Size) &&
            window.Position.EqualsApprox(box.TopLeft))
            return;

        window.PlacedAt = box;
        LayoutContainer.SetAnchorPreset(window, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetMarginLeft(window, box.Left);
        LayoutContainer.SetMarginTop(window, box.Top);
        LayoutContainer.SetMarginRight(window, box.Right);
        LayoutContainer.SetMarginBottom(window, box.Bottom);
    }

    /// <summary>Brings back a window that was dragged, or whose screen shrank, so that none of it is off the screen.</summary>
    private void KeepOnScreen(WGWithinReachWindow window)
    {
        // Not laid out yet, so its position is from the last time.
        if (!window.IsArrangeValid || !window.Size.EqualsApprox(window.SetSize))
            return;

        var position = WGReachLayout.OnScreen(window.Position, window.Size, UIManager.WindowRoot.Size);
        if (!position.EqualsApprox(window.Position))
            PlaceAt(window, UIBox2.FromDimensions(position, window.Size));
    }

    /// <summary>Puts the window over the HUD, as other windows are.</summary>
    private void Float(WGWithinReachWindow window)
    {
        if (window.Parent == UIManager.WindowRoot)
            return;

        window.Orphan();
        window.PlacedAt = null;
        window.Open();
    }
    /// <summary>The part of the screen the hands are on: all of it, or what a separate chat leaves.</summary>
    private static UIBox2 AreaOf(HotbarGui hotbar)
    {
        return hotbar.Parent?.GlobalRect ?? hotbar.GlobalRect;
    }

    /// <summary>Lists what else is on that part of the screen: actions, menu, inventory, targeting doll, alerts and chat.</summary>
    private void FindHud(UIBox2 area)
    {
        _hud.Clear();
        Add(UIManager.GetActiveUIWidgetOrNull<ActionsBar>());
        Add(UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>());
        Add(UIManager.GetActiveUIWidgetOrNull<InventoryGui>());
        Add(UIManager.GetActiveUIWidgetOrNull<TargetingControl>());
        Add(UIManager.GetActiveUIWidgetOrNull<AlertsUI>());
        Add((UIManager.ActiveScreen as InGameScreen)?.ChatBox);

        void Add(Control? control)
        {
            if (control is not { VisibleInTree: true, Width: > 1, Height: > 1 })
                return;

            var box = control.GlobalRect;
            if (box.Left < area.Right && box.Right > area.Left && box.Top < area.Bottom && box.Bottom > area.Top)
                _hud.Add(box);
        }
    }

    /// <summary>The pin at the pointer: moves the window above the hands until it is closed.</summary>
    private void PinAboveHands()
    {
        _pinned = true;
        if (Window is { IsOpen: true } window)
            ShowWindow(window);
        RefreshNow();
    }

    /// <summary>Moves the window to the next place and keeps that as the setting.</summary>
    private void MoveOn()
    {
        var next = Where switch
        {
            WGReachWhere.AboveHands => WGReachWhere.Pointer,
            WGReachWhere.Pointer => WGReachWhere.Drawer,
            _ => WGReachWhere.AboveHands,
        };
        _pinned = false;
        Save(WGWithinReachCVars.Where, (int) next);
        if (Window is { IsOpen: true } window)
            ShowWindow(window);
        RefreshNow();
    }

    private void ShowTab(int count)
    {
        if (_tab is not { Disposed: false })
        {
            _tab = new WGReachTab();
            _tab.OnPressed += _ => Toggle();
        }

        _tab.SetCount(count);
        PlaceTab(show: true);
    }

    private void PlaceTab(bool show = false)
    {
        if (_tab == null || _tab.Parent == null && !show)
            return;

        if (!FindScreen(out var area, out var hands))
        {
            HideTab();
            return;
        }

        if (_tab.Parent == null)
        {
            // Under every window, as it is part of the HUD.
            UIManager.WindowRoot.AddChild(_tab);
            _tab.SetPositionFirst();
        }

        var size = _tab.DesiredSize;
        var left = area.Center.X - size.X / 2;
        var bottom = hands;
        foreach (var storage in _storages)
        {
            if (storage.Left < left + size.X && storage.Right > left)
                bottom = MathF.Min(bottom, storage.Top);
        }

        bottom -= WGReachLayout.Gap;
        if (_tab.Position.EqualsApprox(new Vector2(left, bottom - size.Y)))
            return;

        LayoutContainer.SetAnchorPreset(_tab, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetMarginLeft(_tab, left);
        LayoutContainer.SetMarginTop(_tab, bottom - size.Y);
        LayoutContainer.SetMarginRight(_tab, left + size.X);
        LayoutContainer.SetMarginBottom(_tab, bottom);
    }
    private void HideTab()
    {
        if (_tab is { Parent: not null })
            _tab.Orphan();
    }
}
