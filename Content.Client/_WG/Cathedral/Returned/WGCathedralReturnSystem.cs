using Content.Shared._WG.Cathedral.Returned;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Returned;

/// <summary>A ghost's way back to the Shard: the button among the ghost's others, and the window it opens.</summary>
public sealed partial class WGCathedralReturnSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGCathedralReturnStateEvent? _state;
    private WGCathedralReturnWindow? _window;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGCathedralReturnStateEvent>(OnState);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Forget());
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnAttached);
    }

    /// <summary>Whoever has a body again has nothing to come back from; the server says so anew once they die.</summary>
    private void OnAttached(LocalPlayerAttachedEvent args)
    {
        if (!HasComp<GhostComponent>(args.Entity))
            Forget();
    }

    private void Forget()
    {
        _state = null;
        _window?.Close();
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    private void OnState(WGCathedralReturnStateEvent msg)
    {
        _state = msg;
        if (msg.From == null)
            _window?.Close();
        else
            _window?.SetPlaces(msg.Pilgrims, msg.Choir);
    }

    /// <summary>Puts the button as it should be: gone, waiting with the time that is left, or ready.</summary>
    public void Update(Button button)
    {
        button.Visible = _state?.From != null && HasComp<GhostComponent>(_player.LocalEntity);
        if (!button.Visible)
            return;

        var wait = _state!.From!.Value - _timing.CurTime;
        button.Disabled = wait > TimeSpan.Zero;
        button.Text = button.Disabled
            ? Loc.GetString("wg-cathedral-return-button-wait", ("time", wait.ToString("m\\:ss")))
            : Loc.GetString("wg-cathedral-return-button");
    }

    /// <summary>Asks what they want to come back as.</summary>
    public void Open()
    {
        if (_state?.From == null)
            return;

        _window?.Close();
        _window = new WGCathedralReturnWindow();
        _window.SetPlaces(_state.Pilgrims, _state.Choir);
        _window.Chosen += returnAs => RaiseNetworkEvent(new WGCathedralReturnRequestEvent(returnAs));
        _window.OnClose += () => _window = null;
        _window.OpenCentered();
    }
}
