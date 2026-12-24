using System.Linq;
using Content.Shared._Mono.Shipyard;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationRecords;
using Content.Shared.UserInterface;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Lets a cyborg use electrical machinery within view range without standing beside it. The machinery must be
/// AI-controllable, within range and line of sight, and (when it sits on a ship) either belong to a ship the
/// cyborg can access or sit on an unrestricted ship. Remote use only activates machinery; it never lets a held
/// tool reach further than normal.
/// </summary>
public sealed partial class WGBorgRemoteInteractionSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, InRangeOverrideEvent>(OnBorgInRange);
        SubscribeLocalEvent<BorgChassisComponent, UserOpenActivatableUIAttemptEvent>(OnUserOpenUi);
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnBuiMessageAttempt);
    }

    /// <summary>Whether this entity is electrical machinery a cyborg may work through its wireless link.</summary>
    public bool IsRemoteMachine(EntityUid target)
    {
        if (!TryComp<StationAiWhitelistComponent>(target, out var whitelist) || !whitelist.Enabled)
            return false;

        if (HasComp<ItemComponent>(target) || HasComp<MobStateComponent>(target))
            return false;

        return true;
    }

    /// <summary>Whether the cyborg can work the target from where it stands.</summary>
    public bool CanRemoteUse(EntityUid borg, EntityUid target)
    {
        if (!WGBorgMode.IsSs13(EntityManager, borg) ||
            !TryComp<BorgChassisComponent>(borg, out _))
            return false;

        if (!IsRemoteMachine(target))
            return false;

        if (!_actionBlocker.CanInteract(borg, target))
            return false;

        var remote = CompOrNull<WGBorgRemoteInteractionComponent>(borg);
        var range = remote?.Range ?? 7f;
        if (!IsInRemoteRange(borg, target, range, remote?.RequiresLineOfSight ?? true))
            return false;

        if (remote?.RespectShipAccess != false && !HasShipAccess(borg, target))
            return false;

        return true;
    }

    /// <summary>Whether the cyborg can reach the target normally, without the wireless link.</summary>
    public bool InPhysicalRange(EntityUid borg, EntityUid target)
    {
        var borgXform = Transform(borg);
        var targetXform = Transform(target);

        if (borgXform.MapID != targetXform.MapID)
            return false;

        return _interaction.InRangeUnobstructed(
            (borg, borgXform),
            (target, targetXform),
            targetXform.Coordinates,
            targetXform.LocalRotation,
            SharedInteractionSystem.InteractionRange);
    }

    /// <summary>Whether the cyborg may work machinery belonging to the target's ship.</summary>
    public bool HasShipAccess(EntityUid borg, EntityUid target)
    {
        if (Transform(target).GridUid is not { } grid || !TryComp<WGShipAccessComponent>(grid, out var ship))
            return true;

        // An unlocked or public ship has lifted its access restrictions.
        if (!ship.Locked || ship.Mode == WGShipAccessMode.Public)
            return true;

        if (_shipAccess.IsOwner(borg, grid))
            return true;

        var items = _accessReader.FindPotentialAccessItems(borg);

        if (TryComp<ShipGuestAccessComponent>(grid, out var guests))
        {
            if (guests.GuestCyborgs.Contains(borg))
                return true;

            foreach (var guestCard in guests.GuestIdCards)
            {
                if (items.Contains(guestCard))
                    return true;
            }
        }

        _accessReader.FindStationRecordKeys(borg, out var recordKeys, items);
        foreach (var recordKey in recordKeys)
        {
            var key = _shipAccess.ToKey(recordKey);
            if (ship.AllowList.Any(entry => entry.Key == key))
                return true;

            if (ship.Mode == WGShipAccessMode.Crew && ship.CrewKeys.Contains(key))
                return true;

            if (ship.Mode == WGShipAccessMode.Company && ship.CompanyKeys.Contains(key))
                return true;
        }

        if (ship.Mode == WGShipAccessMode.Faction && _shipAccess.IsFactionGrid(grid, out var factionAccess))
        {
            var tags = _accessReader.FindAccessTags(borg, items);
            if (tags.Any(tag => factionAccess.Contains(tag)))
                return true;
        }

        return false;
    }

    private bool IsInRemoteRange(EntityUid borg, EntityUid target, float range, bool requireLineOfSight)
    {
        if (range <= 0f)
            return false;

        var borgXform = Transform(borg);
        var targetXform = Transform(target);

        if (borgXform.MapID != targetXform.MapID)
            return false;

        if (!requireLineOfSight)
        {
            var borgPos = _transform.GetMapCoordinates((borg, borgXform));
            var targetPos = _transform.GetMapCoordinates((target, targetXform));
            return (borgPos.Position - targetPos.Position).Length() <= range;
        }

        // The overload without the override event checks range and obstructions without recursing.
        return _interaction.InRangeUnobstructed(
            (borg, borgXform),
            (target, targetXform),
            targetXform.Coordinates,
            targetXform.LocalRotation,
            range);
    }

    private void OnBorgInRange(Entity<BorgChassisComponent> ent, ref InRangeOverrideEvent args)
    {
        if (!WGBorgMode.IsSs13(EntityManager, ent.Owner) ||
            args.Handled ||
            !IsRemoteMachine(args.Target))
            return;

        var physical = InPhysicalRange(args.User, args.Target);
        args.Handled = true;
        args.InRange = physical || CanRemoteUse(args.User, args.Target);
    }

    private void OnUserOpenUi(Entity<BorgChassisComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (!WGBorgMode.IsSs13(EntityManager, ent.Owner) ||
            args.Cancelled ||
            !IsRemoteMachine(args.Target))
            return;

        if (InPhysicalRange(ent.Owner, args.Target))
            return;

        if (!CanRemoteUse(ent.Owner, args.Target))
            args.Cancel();
    }

    private void OnBuiMessageAttempt(ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled ||
            !HasComp<BorgChassisComponent>(args.Actor) ||
            !WGBorgMode.IsSs13(EntityManager, args.Actor) ||
            !IsRemoteMachine(args.Target))
            return;

        if (InPhysicalRange(args.Actor, args.Target))
            return;

        if (CanRemoteUse(args.Actor, args.Target))
            return;

        args.Cancel();

        if (_net.IsServer)
            _ui.CloseUi(args.Target, args.UiKey, args.Actor);
    }
}
