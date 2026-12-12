using Content.Shared._WG.LobbyManifest;
using Robust.Shared.Timing;

namespace Content.Client._WG.LobbyManifest;

/// <summary>Opens the lobby crew manifest and keeps it current while it is open (#1432).</summary>
public sealed class WGLobbyManifestSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How often an open manifest asks for a fresh list.</summary>
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(5);

    private WGLobbyManifestWindow? _window;
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        SubscribeNetworkEvent<WGLobbyManifestEvent>(OnManifest);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    /// <summary>Opens the manifest, or brings it to the front, and asks for the list.</summary>
    public void Open()
    {
        if (_window == null)
        {
            _window = new WGLobbyManifestWindow();
            _window.OnClose += () => _window = null;
            _window.OpenCentered();
        }
        else
        {
            _window.MoveToFront();
        }

        Request();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_window != null && _timing.RealTime >= _nextRefresh)
            Request();
    }

    private void Request()
    {
        _nextRefresh = _timing.RealTime + Refresh;
        RaiseNetworkEvent(new WGLobbyManifestRequestEvent());
    }

    private void OnManifest(WGLobbyManifestEvent ev)
    {
        _window?.Update(ev);
    }
}
