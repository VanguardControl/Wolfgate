using System.Numerics;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.ShipAi;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Placeable;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stacks;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.SubFloor;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WithinReach;

/// <summary>
/// Says what a player can reach by hand and does what they ask for in the Within Reach window. The window lists by the
/// same checks that the server makes for each request, and items move by the normal pickup, storage and drop methods.
/// </summary>
public abstract partial class SharedWGWithinReachSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] protected SharedAudioSystem Audio = default!;
    [Dependency] protected SharedContainerSystem Containers = default!;
    [Dependency] protected SharedEntityStorageSystem EntityStorage = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] protected SharedHandsSystem Hands = default!;
    [Dependency] protected SharedInteractionSystem Interaction = default!;
    [Dependency] protected InventorySystem Inventory = default!;
    [Dependency] protected SharedItemSystem Items = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedWGItemKindSystem _itemKinds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private HandPlaceholderSystem _placeholders = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPlayerRateLimitManager _rateLimit = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] protected SharedStorageSystem Storage = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private EntityWhitelistSystem _whitelists = default!;
    [Dependency] protected SharedTransformSystem Xforms = default!;
    [Dependency] protected SharedUserInterfaceSystem Ui = default!;

    private static readonly ProtoId<TagPrototype> HiddenTag = "HideContextMenu";

    /// <summary>How far the player looks for things. Reach is shorter; this only bounds the check for line of sight.</summary>
    private const float SightRange = 4f;

    /// <summary>The most items checked for sight and reach in one go of a run. More than that out of reach ends it.</summary>
    protected const int MaxLooks = 100;

    /// <summary>What <see cref="SharedStorageSystem.CanInsert"/> gives as the reason when there is no room.</summary>
    protected const string NoRoom = "comp-storage-insufficient-capacity";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<WGReachRequestEvent>(OnRequest);
    }

    private void OnRequest(WGReachRequestEvent msg, EntitySessionEventArgs args)
    {
        // Crafted network data can deliver null.
        if (args.SenderSession.AttachedEntity is not { } user || msg.Items is not { Count: <= WGReachRequestEvent.MaxItems })
            return;

        // The player waits for these, so they hear of it if one doesn't start.
        var run = msg.Action == WGReachAction.Fill || msg.Items.Count > 1 && msg.Action is WGReachAction.Store or WGReachAction.Place;
        if (!MayUse(user) || !_blocker.CanInteract(user, null) || !_blocker.CanComplexInteract(user) ||
            _rateLimit.CountAction(args.SenderSession, SharedInteractionSystem.RateLimitKey) != RateLimitStatus.Allowed)
        {
            if (run)
                Tell(user, "wg-within-reach-not-now");
            return;
        }

        EntityUid? target = null;
        if (msg.Target is { } netTarget)
        {
            if (!TryGetEntity(netTarget, out target) || TerminatingOrDeleted(target.Value))
            {
                if (run)
                    Tell(user, "wg-within-reach-target-lost");
                return;
            }
        }

        if (msg.Action == WGReachAction.Open)
        {
            if (target is { } closed)
                Open(user, closed);
            return;
        }

        if (msg.Items.Count == 0)
            return;

        if (run)
        {
            if (target is { } where)
                StartRun(user, msg.Items, where, msg.Action);
            return;
        }

        if (!TryGetEntity(msg.Items[0], out var item) || TerminatingOrDeleted(item.Value))
            return;

        switch (msg.Action)
        {
            case WGReachAction.Hand:
                if (!AddToHeldStack(user, item.Value, msg.Hand) && !TakeInHand(user, item.Value, msg.Hand))
                    Tell(user, HasFreeHand(user) ? "wg-within-reach-cant-take" : "wg-within-reach-hands-full");
                break;

            case WGReachAction.Store when target is { } storage:
                if (!Store(user, item.Value, storage, out var reason))
                    Tell(user, reason == NoRoom ? "wg-within-reach-no-room" : reason ?? "wg-within-reach-cant-store");
                break;

            case WGReachAction.Place when target is { } surface:
                if (!Place(user, item.Value, surface, GetNetEntity(item.Value).Id))
                    Tell(user, HasFreeHand(user) ? "wg-within-reach-cant-place" : "wg-within-reach-hands-full");
                break;

            case WGReachAction.Drop when msg.At is { } at:
                if (!Drop(user, item.Value, GetCoordinates(at)))
                    Tell(user, HasFreeHand(user) ? "wg-within-reach-cant-take" : "wg-within-reach-hands-full");
                break;
        }
    }

    /// <summary>Moves items in runs of ten with the wait of a bag's sweep. Only the server does.</summary>
    protected virtual void StartRun(EntityUid user, List<NetEntity> items, EntityUid target, WGReachAction action)
    {
    }

    /// <summary>Tells the player why nothing happened. Only the server does, as a client can lack part of the reason.</summary>
    protected virtual void Tell(EntityUid user, string message)
    {
    }

    /// <summary>Whether the window is for this body: one with hands that is awake, and no ghost or ship AI.</summary>
    public bool MayUse(EntityUid user)
    {
        return TryComp<HandsComponent>(user, out var hands) && hands.Count > 0 && !HasComp<GhostComponent>(user) &&
               !HasComp<StationAiHeldComponent>(user) && !HasComp<WGShipAiBrainComponent>(user) &&
               !_mobs.IsIncapacitated(user);
    }

    /// <summary>Whether a hand is free. A cyborg's is one with nothing in its gripper.</summary>
    public bool HasFreeHand(EntityUid user)
    {
        foreach (var hand in Hands.EnumerateHands(user))
        {
            if (hand.IsEmpty || HasComp<HandPlaceholderComponent>(hand.HeldEntity))
                return true;
        }

        return false;
    }

    /// <summary>Whether something lies on a floor or in space by itself: not anchored, held, worn, stored or stuck in somebody.</summary>
    public static bool IsLoose(TransformComponent xform)
    {
        return !xform.Anchored && (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid);
    }

    /// <summary>Whether the player can't know that something is there: it is under the floor, stealthed or kept out of menus.</summary>
    public bool IsHidden(EntityUid user, EntityUid target)
    {
        if (_tags.HasTag(target, HiddenTag) || TryComp<SubFloorHideComponent>(target, out var floor) && floor.IsUnderCover)
            return true;

        if (!HasComp<StealthComponent>(target))
            return false;

        var seen = new ExamineAttemptEvent(user);
        RaiseLocalEvent(target, seen);
        return seen.Cancelled;
    }

    /// <summary>Whether the player sees something and can touch it from where they stand.</summary>
    public bool InSightAndReach(EntityUid user, EntityUid target)
    {
        return !IsHidden(user, target) && Interaction.InRangeAndAccessible(user, target) && _examine.InRangeUnOccluded(user, target, SightRange);
    }

    /// <summary>Whether a player's own storage is worn or in their hand.</summary>
    public bool IsOwnBag(EntityUid user, EntityUid bag)
    {
        return Containers.TryGetContainingContainer((bag, null, null), out var container) && container.Owner == user &&
               (Hands.IsHolding(user, bag) || Inventory.HasSlot(user, container.ID));
    }

    /// <summary>
    /// Whether the player could move things in and out of a storage by hand now: their own bag, or one in reach whose
    /// window they have open. Not if it is locked.
    /// </summary>
    public bool CanUseStorage(EntityUid user, EntityUid storage)
    {
        if (!HasComp<StorageComponent>(storage))
            return false;

        if (!IsOwnBag(user, storage) &&
            (!Ui.IsUiOpen(storage, StorageComponent.StorageUiKey.Key, user) || !IsPlaced(storage) || !InSightAndReach(user, storage)))
            return false;

        var attempt = new StorageInteractAttemptEvent(true);
        RaiseLocalEvent(storage, ref attempt);
        return !attempt.Cancelled;
    }

    /// <summary>Whether something stands or lies in the world, and nobody holds, wears or stores it.</summary>
    public bool IsPlaced(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid;
    }

    /// <summary>Whether the player can put things down on a rack or table, or in an open crate.</summary>
    public bool CanPlaceOn(EntityUid user, EntityUid surface)
    {
        return IsSurface(surface) && InSightAndReach(user, surface);
    }

    /// <summary>Whether something is a rack, a table or an open crate. An item with a surface, such as a tray, isn't.</summary>
    public bool IsSurface(EntityUid uid)
    {
        if (!TryComp<PlaceableSurfaceComponent>(uid, out var surface) || !surface.IsPlaceable || !IsPlaced(uid) ||
            HasComp<MobStateComponent>(uid))
            return false;

        return IsOpenCrate(uid, out _) || !HasComp<ItemComponent>(uid) && !IsCrate(uid);
    }

    public bool IsCrate(EntityUid uid)
    {
        SharedEntityStorageComponent? crate = null;
        return EntityStorage.ResolveStorage(uid, ref crate);
    }

    public bool IsOpenCrate(EntityUid uid, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SharedEntityStorageComponent? crate)
    {
        crate = null;
        return EntityStorage.ResolveStorage(uid, ref crate) && crate.Open;
    }

    /// <summary>Whether something in the world holds things and has to be opened first.</summary>
    public bool IsClosed(EntityUid user, EntityUid uid)
    {
        if (HasComp<ItemComponent>(uid) || HasComp<MobStateComponent>(uid) || !IsPlaced(uid))
            return false;

        SharedEntityStorageComponent? crate = null;
        if (EntityStorage.ResolveStorage(uid, ref crate))
            return !crate.Open;

        return TryComp<StorageComponent>(uid, out var storage) && storage.OpenOnActivate &&
               !Ui.IsUiOpen(uid, StorageComponent.StorageUiKey.Key, user);
    }

    /// <summary>Whether an item lies in reach, or in a storage the player can use.</summary>
    public bool CanReachItem(EntityUid user, EntityUid item)
    {
        if (!HasComp<ItemComponent>(item))
            return false;

        if (Containers.TryGetContainingContainer((item, null, null), out var container))
            return container.ID == StorageComponent.ContainerId && CanUseStorage(user, container.Owner);

        return IsLoose(Transform(item)) && InSightAndReach(user, item);
    }

    /// <summary>Whether the player may take an item now, by all that a normal pickup asks.</summary>
    public bool CanTake(EntityUid user, EntityUid item)
    {
        if (item == user || TerminatingOrDeleted(item) || !TryComp<ItemComponent>(item, out var comp) ||
            TryComp<PhysicsComponent>(item, out var physics) && physics.BodyType == BodyType.Static && !comp.PickupStatic ||
            !CanReachItem(user, item) || HasComp<BorgChassisComponent>(user) && !_placeholders.WgAnyHandTakes(user, item))
            return false;

        if (Containers.TryGetContainingContainer((item, null, null), out var container) && !Containers.CanRemove(item, container))
            return false;

        return _blocker.CanInteract(user, item) && Interaction.WgMayUse(user, item) && _blocker.CanPickup(user, item);
    }

    /// <summary>
    /// Adds a stack to one of its kind already in hand, as a click on it in the world does: in the hand asked for, or in the
    /// active one and then the others. What doesn't fit stays where it is. False if nothing was added.
    /// </summary>
    public bool AddToHeldStack(EntityUid user, EntityUid item, string? hand = null)
    {
        if (!HasComp<StackComponent>(item) || !CanTake(user, item))
            return false;

        IEnumerable<EntityUid> held = hand == null
            ? Hands.EnumerateHeld(user)
            : Hands.TryGetHand(user, hand, out var named) && named.HeldEntity is { } one
                ? new[] { one }
                : Array.Empty<EntityUid>();

        Containers.TryGetContainingContainer((item, null, null), out var from);
        var added = false;
        foreach (var stack in held)
        {
            if (!_stacks.WgMergeInto(item, stack))
                continue;

            added = true;
            Interaction.DoContactInteraction(user, stack);
        }

        if (added && from != null && TryComp<StorageComponent>(from.Owner, out var storage))
            Audio.PlayPredicted(storage.StorageRemoveSound, from.Owner, user);

        return added;
    }

    /// <summary>Takes an item into the named hand, or into any that is free.</summary>
    public bool TakeInHand(EntityUid user, EntityUid item, string? hand = null)
    {
        if (!CanTake(user, item))
            return false;

        Containers.TryGetContainingContainer((item, null, null), out var from);
        if (!PickUp(user, item, hand))
            return false;

        if (from != null && TryComp<StorageComponent>(from.Owner, out var storage))
            Audio.PlayPredicted(storage.StorageRemoveSound, from.Owner, user);

        Interaction.DoContactInteraction(user, item);
        return true;
    }

    private bool PickUp(EntityUid user, EntityUid item, string? hand)
    {
        if (HasComp<BorgChassisComponent>(user))
            return _placeholders.WgTryPickup(user, item, hand);

        return hand == null
            ? Hands.TryPickupAnyHand(user, item, animateUser: false)
            : Hands.TryPickup(user, item, hand, animateUser: false);
    }

    /// <summary>Puts an item into a storage the player can use.</summary>
    /// <param name="reason">The locale key of why it doesn't go in, if the storage gave one.</param>
    public bool Store(EntityUid user, EntityUid item, EntityUid storage, out string? reason, bool playSound = true)
    {
        reason = null;
        if (!TryComp<StorageComponent>(storage, out var comp) || comp.Container.Contains(item) || !CanUseStorage(user, storage) ||
            !_blocker.CanInteract(user, storage) || !Interaction.WgMayUse(user, storage) ||
            !Storage.CanInsert(storage, item, out reason, comp))
            return false;

        if (!CanTake(user, item))
        {
            reason = "wg-within-reach-cant-take";
            return false;
        }

        // Written before the item joins a stack and is gone.
        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(user):player} is inserting {ToPrettyString(item):item} into {ToPrettyString(storage):storage} from what is in reach");
        if (!Storage.PlayerInsertEntityInWorld((storage, comp), user, item, playSound))
            return false;

        if (!TerminatingOrDeleted(item))
            Interaction.DoContactInteraction(user, item);
        return true;
    }

    /// <summary>Puts an item onto a rack or table, or into an open crate. It goes through a free hand, as it would by clicks.</summary>
    /// <param name="index">Spreads the items of a run over the surface.</param>
    public bool Place(EntityUid user, EntityUid item, EntityUid surface, int index)
    {
        if (!CanPlaceOn(user, surface) || !_blocker.CanInteract(user, surface) || !Interaction.WgMayUse(user, surface) ||
            !TakeInHand(user, item) || !Hands.TryDrop(user, item))
            return false;

        if (TerminatingOrDeleted(item))
            return true;

        Xforms.SetCoordinates(item, Xforms.WithEntityId(SpotOn(surface, index), Transform(surface).ParentUid));
        return true;
    }

    /// <summary>Puts an item down at a point, or as near to it as the player's arm gets.</summary>
    public bool Drop(EntityUid user, EntityUid item, EntityCoordinates at)
    {
        return at.IsValid(EntityManager) && Xforms.GetMapId(at) == Transform(user).MapID && TakeInHand(user, item) &&
               Hands.TryDrop(user, item, at);
    }

    /// <summary>A point on a surface. What lies in an open crate has to be near its middle to be shut in.</summary>
    private EntityCoordinates SpotOn(EntityUid surface, int index)
    {
        var middle = Vector2.Zero;
        var radius = 0.28f;
        if (IsOpenCrate(surface, out var crate))
        {
            middle = crate.EnteringOffset;
            radius = crate.EnteringRange * 0.5f;
        }
        else if (TryComp<PlaceableSurfaceComponent>(surface, out var comp) && comp.PlaceCentered)
        {
            return new EntityCoordinates(surface, comp.PositionOffset);
        }

        // Turning by the golden angle, so neighbours in a run don't lie on each other.
        var angle = index % 360 * 2.4f;
        var distance = radius * MathF.Sqrt((index % 10 + 0.5f) / 10f);
        return new EntityCoordinates(surface, middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance);
    }

    private void Open(EntityUid user, EntityUid target)
    {
        // A crate that was opened meanwhile would be shut by this.
        if (IsClosed(user, target) && InSightAndReach(user, target))
            Interaction.InteractionActivate(user, target);
    }
}
