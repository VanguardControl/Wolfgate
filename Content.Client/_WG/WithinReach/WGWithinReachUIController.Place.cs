using System.Numerics;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client._WG.WithinReach.UI;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._WG.WithinReach;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach;

// Where the window and its tab stand on the screen.
public sealed partial class WGWithinReachUIController
{
    /// <summary>Space between the hands and what stands on them.</summary>
    private const float DockGap = 4f;

    private readonly List<UIBox2> _hud = new();
    private BoxContainer? _dock;
    private WGReachTab? _tab;
    private bool _pinned;

    /// <summary>Where the window is: the setting, or above the hands after its pin was pressed.</summary>
    public WGReachWhere Where => _pinned ? WGReachWhere.AboveHands : (WGReachWhere) _cfg.GetCVar(WGWithinReachCVars.Where);

    /// <summary>Whether the tab with the count is on the screen.</summary>
    public bool ShowsTab => _tab is { Parent: not null };

    private void ShowWindow(WGWithinReachWindow window)
    {
        PlaceWindow(window);
        if (!window.IsOpen)
            Float(window);

        // Beside the pointer once, as it opens. It stays there then, or where the player drags it.
        if (Where == WGReachWhere.Pointer)
        {
            var box = WGReachLayout.Pointer(UIManager.MousePositionScaled.Position, UIManager.WindowRoot.Size);
            Resize(window, box.Size);
            LayoutContainer.SetPosition(window, box.TopLeft);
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
                Float(window);
                return;

            case WGReachWhere.Drawer:
                Float(window);
                PlaceDrawer(window);
                return;

            default:
                PlaceTray(window);
                return;
        }
    }

    private void PlaceTray(WGWithinReachWindow window)
    {
        // Without a hotbar, as on a screen that is being swapped, the window waits at the bottom of the screen.
        if (UIManager.GetActiveUIWidgetOrNull<HotbarGui>() is not { VisibleInTree: true } hotbar || Dock(hotbar) is not { } dock)
        {
            Float(window);
            var root = UIManager.WindowRoot.Size;
            Resize(window, new Vector2(MathF.Min(690, root.X), 280));
            LayoutContainer.SetPosition(window, new Vector2((root.X - window.SetSize.X) / 2, root.Y - window.SetSize.Y - 90));
            return;
        }

        if (window.Parent != dock)
        {
            window.Orphan();
            dock.AddChild(window);
        }

        var hands = hotbar.HandContainer.Parent!;
        var area = AreaOf(hotbar);
        FindHud(area);
        Resize(window, WGReachLayout.Tray(area, hands.GlobalPosition.Y - DockGap, StorageHeight(hotbar, dock, hands), _hud));
    }

    private void PlaceDrawer(WGWithinReachWindow window)
    {
        var hotbar = UIManager.GetActiveUIWidgetOrNull<HotbarGui>();
        var area = hotbar is { VisibleInTree: true } ? AreaOf(hotbar) : UIBox2.FromDimensions(Vector2.Zero, UIManager.WindowRoot.Size);
        FindHud(area);

        if (hotbar is { VisibleInTree: true, HandContainer.Parent: { } hands })
        {
            _hud.Add(hands.GlobalRect);
            AddStorages(hotbar.SingleStorageContainer);
            AddStorages(hotbar.LeftStorageContainer);
            AddStorages(hotbar.RightStorageContainer);
        }

        var box = WGReachLayout.Drawer(area, _hud);
        Resize(window, box.Size);
        if (window.Position != box.TopLeft)
            LayoutContainer.SetPosition(window, box.TopLeft);
    }

    private void AddStorages(Control container)
    {
        foreach (var storage in container.Children)
        {
            if (storage is { Visible: true, Height: > 1 })
                _hud.Add(storage.GlobalRect);
        }
    }

    private static void Resize(WGWithinReachWindow window, Vector2 size)
    {
        if (window.SetSize.EqualsApprox(size))
            return;

        window.SetSize = size;
        window.SetCompact(WGReachLayout.IsCompact(size));
    }

    /// <summary>Puts the window over the HUD, as other windows are.</summary>
    private void Float(WGWithinReachWindow window)
    {
        if (window.Parent == UIManager.WindowRoot)
            return;

        window.Orphan();
        window.Open();
    }

    /// <summary>
    /// The room between the hands and the storage windows docked over them. What stands in it pushes those windows up, so
    /// it covers neither, in both layouts of the HUD.
    /// </summary>
    private BoxContainer? Dock(HotbarGui hotbar)
    {
        if (hotbar.HandContainer.Parent is not { Parent: { } column } hands)
            return null;

        // A screen that is swapped takes what stands on it along.
        if (_dock is not { Disposed: false })
        {
            _dock = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalAlignment = Control.HAlignment.Center,
                Margin = new Thickness(0, 0, 0, DockGap),
            };
        }

        if (_dock.Parent != column)
        {
            _dock.Orphan();
            column.AddChild(_dock);
        }

        var index = hands.GetPositionInParent();
        var own = _dock.GetPositionInParent();
        if (own != index - 1)
            _dock.SetPositionInParent(own < index ? index - 1 : index);

        return _dock;
    }

    private static bool HasStorages(HotbarGui hotbar)
    {
        return HasVisible(hotbar.SingleStorageContainer) || HasVisible(hotbar.LeftStorageContainer) ||
               HasVisible(hotbar.RightStorageContainer);
    }

    private static bool HasVisible(Control container)
    {
        foreach (var child in container.Children)
        {
            if (child.Visible)
                return true;
        }

        return false;
    }

    private static float StorageHeight(HotbarGui hotbar, Control dock, Control hands)
    {
        return HasStorages(hotbar)
            ? MathF.Max(0, hands.Parent!.DesiredSize.Y - dock.DesiredSize.Y - hands.DesiredSize.Y)
            : 0f;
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

        if (UIManager.GetActiveUIWidgetOrNull<HotbarGui>() is not { } hotbar || Dock(hotbar) is not { } dock)
        {
            HideTab();
            return;
        }

        if (_tab.Parent == dock)
            return;

        _tab.Orphan();
        dock.AddChild(_tab);
    }

    private void HideTab()
    {
        if (_tab is { Parent: not null })
            _tab.Orphan();
    }
}
