using Content.Shared.Shuttles.BUIStates;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._WG.AsfWatch;

/// <summary>Joins the two independent message streams, regardless of which arrives first.</summary>
public sealed partial class WGWatchLink : EntitySystem
{
    private readonly Dictionary<NetEntity, WGWatchWindow> _windows = new();
    private WGWatchEui? _private;

    internal void Attach(EntityUid desk, WGWatchWindow window)
    {
        var id = GetNetEntity(desk);
        _windows[id] = window;
        window.Detached += () =>
        {
            if (_windows.GetValueOrDefault(id) == window)
                _windows.Remove(id);
            if (_private?.Console == window)
                _private.Console = null;
        };
        if (_private?.Snapshot.Desk == id)
            UpdateDesk(_private);
    }

    internal void UpdateDesk(WGWatchEui view)
    {
        if (_private != null && view != _private)
            Forget(_private);
        _private = view;
        if (!_windows.TryGetValue(view.Snapshot.Desk, out var window))
        {
            view.Console?.RefreshDesk(null);
            view.Console = null;
            return;
        }
        view.Console = window;
        window.RefreshDesk(view);
    }

    internal void Forget(WGWatchEui view)
    {
        view.Console?.RefreshDesk(null);
        view.Console = null;
        if (_private == view)
            _private = null;
    }
}

/// <summary>Only the table's public chart is available away from the navigation console.</summary>
[UsedImplicitly]
public sealed class WGAsfWatchChartBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<WGWatchWindow>();
        window.Start(Owner, true);
        EntMan.System<WGWatchLink>().Attach(Owner, window);
    }
}

/// <summary>Lantern mass scanner, using the normal navigation state and the radar waypoint channel.</summary>
[UsedImplicitly]
public sealed class WGWatchRadarBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGWatchWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGWatchWindow>();
        _window.Start(Owner, false);
        EntMan.System<WGWatchLink>().Attach(Owner, _window);
        if (State is NavBoundUserInterfaceState data)
            _window.UpdateRadar(data.State);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is NavBoundUserInterfaceState data)
            _window?.UpdateRadar(data.State);
    }
}
