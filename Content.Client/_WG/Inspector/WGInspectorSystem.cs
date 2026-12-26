using System.Linq;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Inspector;
using Robust.Client.Console;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Client._WG.Inspector;

/// <summary>
/// Opens the Inspector's windows, one for each entity, and carries their requests to the server and the answers back.
/// Other code opens one with <see cref="Open"/> or the console command <c>inspect</c>.
/// </summary>
public sealed partial class WGInspectorSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IViewVariablesManager _vvm = default!;

    private readonly Dictionary<NetEntity, WGInspectorWindow> _windows = new();

    /// <summary>Reads what the client itself has of an entity.</summary>
    public WGInspectorClientValues ClientValues { get; private set; } = default!;

    public override void Initialize()
    {
        base.Initialize();
        ClientValues = new WGInspectorClientValues(EntityManager, _vvm, new WGInspectorFormat(EntityManager, _serialization));
        SubscribeNetworkEvent<WGInspectorView>(OnView);
        SubscribeNetworkEvent<WGInspectorResult>(OnResult);
        SubscribeNetworkEvent<WGInspectorAddable>(OnAddable);
        SubscribeNetworkEvent<WGInspectorMany>(OnMany);
        _admin.AdminStatusUpdated += OnAdminStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.AdminStatusUpdated -= OnAdminStatus;
        CloseAll();
    }

    /// <summary>Whether the player may use the Inspector. The server checks again on every request.</summary>
    public bool CanLook()
    {
        return _admin.GetAdminData() is { } data && WGInspectorPermissions.CanLook(data.Flags);
    }

    /// <summary>Opens the Inspector on an entity, or brings its window to the front.</summary>
    public void Open(NetEntity entity)
    {
        if (!entity.IsValid() || !CanLook())
            return;

        // The server knows nothing of an entity that only this client has; the engine's window shows it.
        if (entity.IsClientSide())
        {
            OpenEngineWindow(entity);
            return;
        }

        if (_windows.TryGetValue(entity, out var open))
        {
            open.MoveToFront();
            return;
        }

        var window = new WGInspectorWindow(entity, this);
        window.OnClose += () => _windows.Remove(entity);
        _windows[entity] = window;
        window.OpenCentered();
        window.Refresh();
    }

    /// <summary>The window open on an entity, or null.</summary>
    public WGInspectorWindow? Window(NetEntity entity)
    {
        return _windows.GetValueOrDefault(entity);
    }

    /// <summary>Opens the engine's own View Variables window.</summary>
    public void OpenEngineWindow(NetEntity entity)
    {
        _console.ExecuteCommand($"vv {entity}");
    }

    /// <summary>Opens the Player Panel of a player.</summary>
    public void OpenPlayerPanel(string player)
    {
        _console.ExecuteCommand($"playerpanel \"{player}\"");
    }

    /// <summary>Sends a request of a window.</summary>
    public void Send(EntityEventArgs request)
    {
        RaiseNetworkEvent(request);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_windows.Count == 0)
            return;

        foreach (var window in _windows.Values)
        {
            window.Tick(_timing.RealTime);
        }
    }

    private void OnView(WGInspectorView view)
    {
        if (_windows.TryGetValue(view.Entity, out var window))
            window.Apply(view);
    }

    private void OnResult(WGInspectorResult result)
    {
        if (_windows.TryGetValue(result.Entity, out var window))
            window.ShowResult(result);
    }

    private void OnAddable(WGInspectorAddable addable)
    {
        if (_windows.TryGetValue(addable.Entity, out var window))
            window.PickComponent(addable.Components);
    }

    private void OnMany(WGInspectorMany many)
    {
        if (_windows.TryGetValue(many.Entity, out var window))
            window.ShowMany(many);
    }

    private void OnAdminStatus()
    {
        if (!CanLook())
            CloseAll();
    }

    private void CloseAll()
    {
        foreach (var window in _windows.Values.ToList())
        {
            window.Close();
        }

        _windows.Clear();
    }
}
