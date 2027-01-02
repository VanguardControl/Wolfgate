using Content.Server._WG.LockableButtons;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.ActionBlocker;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Timing;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>
/// Override: a door, a switch or a console across the room, worked as the psion's own hand would work it, with their own
/// access. A console's window stays open while they can see it, but there is no hand there to put anything in or take it out.
/// </summary>
public sealed partial class WGPsionicOverrideSystem : SharedWGPsionicOverrideSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.5);

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnMessage);
        SubscribeLocalEvent<WGPsionicOverridingComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGPsionicOverridingComponent, WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>Works one thing from afar. False, with why, if the psion couldn't have done it standing beside it.</summary>
    public bool Work(EntityUid psion, EntityUid target, float range, EntityWhitelist consoles, out string? refusal)
    {
        refusal = Refusal(psion, target, range, consoles) is { } why ? Loc.GetString(why) : null;
        return refusal == null;
    }

    /// <summary>Works it, or says why it can't be.</summary>
    private string? Refusal(EntityUid psion, EntityUid target, float range, EntityWhitelist consoles)
    {
        if (!_blocker.CanComplexInteract(psion) || !_blocker.CanInteract(psion, target))
            return "wg-psionics-override-no-hands";

        if (TryComp<DoorComponent>(target, out var door))
        {
            if (!door.ClickOpen)
                return "wg-psionics-override-nothing";

            if (!_doors.HasAccess(target, psion, door))
                return "wg-psionics-override-access";

            return _doors.TryToggleDoor(target, door, psion) ? null : "wg-psionics-override-stuck";
        }

        if (_whitelist.IsValid(consoles, target))
            return Open(psion, target, range) ? null : "wg-psionics-override-stuck";

        if (!HasComp<SignalSwitchComponent>(target) && !HasComp<TwoWayLeverComponent>(target))
            return HasComp<ActivatableUIComponent>(target) ? "wg-psionics-override-hand" : "wg-psionics-override-nothing";

        var press = new SwitchPressAttemptEvent(psion);
        RaiseLocalEvent(target, ref press);
        if (press.Cancelled)
            return "wg-psionics-override-access";

        return Activate(psion, target) ? null : "wg-psionics-override-stuck";
    }

    /// <summary>Opens a console's window from across the room, in place of the last one.</summary>
    private bool Open(EntityUid psion, EntityUid target, float range)
    {
        Stop(psion);
        var over = AddComp<WGPsionicOverridingComponent>(psion);
        over.Target = target;
        over.Range = range;
        Dirty(psion, over);
        if (Activate(psion, target) && HasWindow(psion, target))
            return true;

        RemComp<WGPsionicOverridingComponent>(psion);
        return false;
    }

    /// <summary>What a hand on it does, without the hand: it leaves no prints.</summary>
    private bool Activate(EntityUid psion, EntityUid target)
    {
        if (TryComp<UseDelayComponent>(target, out var delay) && _delay.IsDelayed((target, delay)))
            return false;

        var press = new ActivateInWorldEvent(psion, target, true);
        RaiseLocalEvent(target, press, true);
        if (press.Handled && delay != null)
            _delay.TryResetDelay((target, delay));

        return press.Handled;
    }

    /// <summary>Closes the console a psion has open across the room, if they have one.</summary>
    public void Stop(EntityUid psion)
    {
        if (!TryComp<WGPsionicOverridingComponent>(psion, out var over))
            return;

        var target = over.Target;
        RemComp<WGPsionicOverridingComponent>(psion);
        if (TryComp<ActivatableUIComponent>(target, out var ui) && ui.Key != null)
            _ui.CloseUi(target, ui.Key, psion);
    }

    private bool HasWindow(EntityUid psion, EntityUid target)
    {
        return TryComp<ActivatableUIComponent>(target, out var ui) && ui.Key != null && _ui.IsUiOpen(target, ui.Key, psion);
    }

    /// <summary>Nothing goes into a slot or comes out of one, unless they have walked over after all.</summary>
    private void OnMessage(ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled
            || args.Message is not ItemSlotButtonPressedEvent
            || !TryComp<WGPsionicOverridingComponent>(args.Actor, out var over) || over.Target != args.Target
            || _interaction.InRangeUnobstructed(args.Actor, args.Target))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-psionics-override-slot"), args.Target, args.Actor);
    }

    /// <summary>What a console hands over stays there until somebody walks across for it.</summary>
    private void OnPickup(Entity<WGPsionicOverridingComponent> ent, ref PickupAttemptEvent args)
    {
        if (_transform.InRange(args.Item, ent.Comp.Target, 1f) && !_interaction.InRangeUnobstructed(ent.Owner, args.Item))
            args.Cancel();
    }

    private void OnLetGo(Entity<WGPsionicOverridingComponent> ent, ref WGPsionicLetGoEvent args)
    {
        Stop(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckEvery;
        var query = EntityQueryEnumerator<WGPsionicOverridingComponent>();
        while (query.MoveNext(out var uid, out var over))
        {
            if (TerminatingOrDeleted(over.Target) || !HasWindow(uid, over.Target) || !InSight((uid, over)) || _bodies.IsCarried(uid))
                Stop(uid);
        }
    }

    private bool InSight(Entity<WGPsionicOverridingComponent> ent)
    {
        return _examine.InRangeUnOccluded(ent.Owner, _transform.GetMapCoordinates(ent.Comp.Target), ent.Comp.Range);
    }
}
