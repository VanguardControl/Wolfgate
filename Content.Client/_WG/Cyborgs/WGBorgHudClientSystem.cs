using Content.Shared._WG.Cyborgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.Client._WG.Cyborgs;

/// <summary>
/// Keeps the server's HUD state for the locally controlled cyborg, mounts the HUD on the game screen and sends the
/// tray and module button requests back to the server.
/// </summary>
public sealed partial class WGBorgHudClientSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _player = default!;

    public WGBorgHudStateEvent? State { get; private set; }

    public WGBorgHud? Hud { get; private set; }

    public event Action? StateChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGBorgHudStateEvent>(OnState);
        SubscribeLocalEvent<BorgChassisComponent, LocalPlayerAttachedEvent>(OnLocalAttached);
        SubscribeLocalEvent<BorgChassisComponent, LocalPlayerDetachedEvent>(OnLocalDetached);
    }

    public override void Shutdown()
    {
        RemoveHud();
        base.Shutdown();
    }

    private void OnState(WGBorgHudStateEvent ev)
    {
        // Ignore stale states for a previous or other cyborg so they cannot recreate the HUD or hide the hotbar.
        if (_player.LocalEntity is not { } attached ||
            !TryComp<BorgChassisComponent>(attached, out _) ||
            GetNetEntity(attached) != ev.Borg)
            return;

        State = ev;
        if (ev.Visible)
        {
            EnsureHud();
            Hud?.SetState(ev);
        }
        else
        {
            RemoveHud();
        }

        StateChanged?.Invoke();
    }

    private void OnLocalAttached(EntityUid uid, BorgChassisComponent component, LocalPlayerAttachedEvent args)
    {
        RequestState();
    }

    private void OnLocalDetached(EntityUid uid, BorgChassisComponent component, LocalPlayerDetachedEvent args)
    {
        State = null;
        RemoveHud();
        StateChanged?.Invoke();
    }

    private void EnsureHud()
    {
        if (Hud != null)
            return;

        Hud = new WGBorgHud(this);
        _ui.PopupRoot.AddChild(Hud);
        LayoutContainer.SetAnchorPreset(Hud, LayoutContainer.LayoutPreset.Wide);
    }

    private void RemoveHud()
    {
        if (Hud == null)
            return;

        Hud.RestoreHotbar();
        Hud.Orphan();
        Hud = null;
    }

    public void RequestState()
    {
        RaiseNetworkEvent(new WGBorgHudRequestEvent());
    }

    public void Select(NetEntity module, int index, bool droppable)
    {
        RaiseNetworkEvent(new WGBorgHudSelectEvent(module, index, droppable));
    }

    public void ActivateSlot(int slot)
    {
        RaiseNetworkEvent(new WGBorgHudSlotEvent(slot));
    }

    public void StoreActive()
    {
        RaiseNetworkEvent(new WGBorgHudStoreEvent());
    }

    public void OpenPda()
    {
        RaiseNetworkEvent(new WGBorgHudPdaEvent());
    }
}
