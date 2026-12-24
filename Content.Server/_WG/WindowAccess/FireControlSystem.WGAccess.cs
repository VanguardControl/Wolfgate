using Content.Shared._Mono.FireControl;
using Content.Shared._WG.WindowAccess;
using Content.Shared.ActionBlocker;
using Content.Shared.Ghost;
using Content.Shared.Silicons.StationAi;

namespace Content.Server._Mono.FireControl;

public sealed partial class FireControlSystem
{
    [Dependency] private ActionBlockerSystem _wgBlocker = default!;
    [Dependency] private WGWindowAccessSystem _wgAccess = default!;

    /// <summary>
    /// Whether an actor keeps the gunnery window that just opened: whoever could open it by using the console, which takes
    /// in people beside it, spectators and an AI whose ship and cameras cover it.
    /// </summary>
    private bool WGAdmit(EntityUid console, BoundUIOpenedEvent args)
    {
        return args.UiKey is not FireControlConsoleUiKey.Key ||
               _wgAccess.Admit(console, args.UiKey, args.Actor, _wgAccess.MayOpen(console, args.UiKey, args.Actor));
    }

    /// <summary>
    /// Whether an actor with the gunnery window open may work the guns. Asked for every shot and cursor move:
    /// <see cref="WGAdmit"/> has checked everyone on opening, so only spectators and AIs are asked again.
    /// </summary>
    internal bool WGMayWork(EntityUid console, EntityUid actor)
    {
        return !HasComp<GhostComponent>(actor) && !HasComp<StationAiHeldComponent>(actor) ||
               _wgBlocker.CanInteract(actor, console);
    }
}
