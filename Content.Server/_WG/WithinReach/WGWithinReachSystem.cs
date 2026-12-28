using Content.Server.Popups;
using Content.Shared._WG.WithinReach;
using Content.Shared.DoAfter;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.WithinReach;

/// <summary>
/// Runs Take These and Put Away: ten items at a time, each ten after the wait a bag's sweep has for them, until all are
/// done, the player moves or is hurt, or nothing more fits.
/// </summary>
public sealed partial class WGWithinReachSystem : SharedWGWithinReachSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long a run waits for the rest of its items. The client sends them all at once.</summary>
    private static readonly TimeSpan MoreWait = TimeSpan.FromSeconds(1);

    private static readonly AudioParams StoreSound = AudioParams.Default.WithMaxDistance(7f).WithVolume(-2f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGReachRunComponent, WGReachRunDoAfterEvent>(OnRunDoAfter);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var runs = EntityQueryEnumerator<WGReachRunComponent>();
        while (runs.MoveNext(out var uid, out var run))
        {
            // The rest never came.
            if (run.Waiting && !MayGetMore(run))
                NextBatch((uid, run));
        }
    }

    protected override void Tell(EntityUid user, string message)
    {
        _popup.PopupEntity(Loc.GetString(message), user, user);
    }

    protected override void StartRun(EntityUid user, List<NetEntity> items, EntityUid target, WGReachAction action, bool unfinished)
    {
        var place = action == WGReachAction.Place;
        if (TryComp<WGReachRunComponent>(user, out var old) && _doAfter.GetStatus(old.DoAfter) == DoAfterStatus.Running)
            return;

        if (place ? !CanPlaceOn(user, target) : !CanUseStorage(user, target))
            return;

        if (place && !HasFreeHand(user))
        {
            Tell(user, "wg-within-reach-hands-full");
            return;
        }

        RemComp<WGReachRunComponent>(user);
        var run = AddComp<WGReachRunComponent>(user);
        run.Target = target;
        run.Place = place;
        run.OnlyBelonging = action == WGReachAction.Fill;
        AddItems(run, items);

        if (run.OnlyBelonging)
        {
            run.Items = PickForBelt(user, target, run.Items);
            if (run.Items.Count == 0)
            {
                Tell(user, "wg-within-reach-belt-complete");
                RemComp<WGReachRunComponent>(user);
                return;
            }
        }
        else if (unfinished)
            run.MoreBy = _timing.CurTime + MoreWait;

        NextBatch((user, run));
    }

    protected override void AddToRun(EntityUid user, List<NetEntity> items, EntityUid target, WGReachAction action, bool unfinished)
    {
        if (action is not (WGReachAction.Store or WGReachAction.Place) || !TryComp<WGReachRunComponent>(user, out var run) ||
            run.OnlyBelonging || run.Target != target || run.Place != (action == WGReachAction.Place))
            return;

        AddItems(run, items);
        if (!unfinished)
            run.MoreBy = null;
        if (run.Waiting)
            NextBatch((user, run));
    }

    /// <summary>Whether a run has room for more items and the client may still send them.</summary>
    private bool MayGetMore(WGReachRunComponent run)
    {
        return run.MoreBy > _timing.CurTime && run.Items.Count < WGReachRequestEvent.MaxRun;
    }

    private void AddItems(WGReachRunComponent run, List<NetEntity> items)
    {
        var known = new HashSet<EntityUid>(run.Items);
        foreach (var net in items)
        {
            if (run.Items.Count >= WGReachRequestEvent.MaxRun)
                return;

            if (TryGetEntity(net, out var item) && known.Add(item.Value))
                run.Items.Add(item.Value);
        }
    }

    /// <summary>Picks the next ten and starts the wait for them, or ends the run.</summary>
    private void NextBatch(Entity<WGReachRunComponent> ent)
    {
        var (user, run) = ent;
        run.Batch.Clear();
        run.Waiting = false;
        if (!CanUseTarget(user, run))
        {
            Tell(user, "wg-within-reach-target-lost");
            RemComp<WGReachRunComponent>(user);
            return;
        }

        var delay = 0f;
        var looks = 0;
        while (looks < MaxLooks && run.Next < run.Items.Count && run.Batch.Count < StorageComponent.AreaPickupLimit)
        {
            var item = run.Items[run.Next++];
            if (!MayFit(run, item))
                continue;

            looks++;
            if (!CanTake(user, item))
                continue;

            run.Batch.Add(item);
            delay += Items.GetItemSizeWeight(Comp<ItemComponent>(item).Size) * SharedStorageSystem.AreaInsertDelayPerItem;
        }

        if (run.Batch.Count == 0)
        {
            // All had their turn, but the rest is on its way.
            if (run.Next >= run.Items.Count && MayGetMore(run))
            {
                run.Waiting = true;
                return;
            }

            Finish(ent);
            return;
        }

        var args = new DoAfterArgs(EntityManager, user, delay, new WGReachRunDoAfterEvent(), user, target: run.Target)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };

        // Without a wait the event has come and gone by the time this returns, and the run may be over.
        if (!_doAfter.TryStartDoAfter(args, out var id))
            RemComp<WGReachRunComponent>(user);
        else if (!run.Deleted && _doAfter.GetStatus(id) == DoAfterStatus.Running)
            run.DoAfter = id;
    }

    /// <summary>Whether the bag is still at hand, or the rack or crate still in reach and open.</summary>
    private bool CanUseTarget(EntityUid user, WGReachRunComponent run)
    {
        return run.Place ? CanPlaceOn(user, run.Target) : CanUseStorage(user, run.Target);
    }

    /// <summary>Whether an item goes into the target at all. Asked first, as it is what most fail once a bag is full.</summary>
    private bool MayFit(WGReachRunComponent run, EntityUid item)
    {
        if (TerminatingOrDeleted(item) || !HasComp<ItemComponent>(item) || run.OnlyBelonging && !BelongsIn(run.Target, item))
            return false;

        if (run.Place || Storage.CanInsert(run.Target, item, out var reason))
            return true;

        run.Full |= reason == NoRoom;
        return false;
    }

    private void OnRunDoAfter(Entity<WGReachRunComponent> ent, ref WGReachRunDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Cancelled)
        {
            RemComp<WGReachRunComponent>(ent);
            return;
        }

        if (ent.Comp.Place)
            PlaceBatch(ent);
        else
            StoreBatch(ent);

        if (!TerminatingOrDeleted(ent) && !ent.Comp.Deleted)
            NextBatch(ent);
    }

    private void PlaceBatch(Entity<WGReachRunComponent> ent)
    {
        foreach (var item in ent.Comp.Batch)
        {
            if (Place(ent, item, ent.Comp.Target, ent.Comp.Moved))
                ent.Comp.Moved++;
        }
    }

    /// <summary>Stores the ten, with the sound and the flight of a bag's sweep.</summary>
    private void StoreBatch(Entity<WGReachRunComponent> ent)
    {
        var bag = ent.Comp.Target;
        if (!TryComp<StorageComponent>(bag, out var storage))
            return;

        var bagXform = Transform(bag);
        var origin = bagXform.ParentUid.IsValid() ? bagXform.ParentUid : bag;
        var stored = new List<NetEntity>();
        var positions = new List<NetCoordinates>();
        var angles = new List<Angle>();
        var moved = false;
        foreach (var item in ent.Comp.Batch)
        {
            if (TerminatingOrDeleted(item))
                continue;

            var xform = Transform(item);
            var loose = IsLoose(xform);
            var position = Xforms.ToCoordinates(origin, Xforms.GetMapCoordinates(item, xform));
            var angle = xform.LocalRotation;
            if (!Store(ent, item, bag, out var reason, playSound: false))
            {
                ent.Comp.Full |= reason == NoRoom;
                continue;
            }

            moved = true;
            ent.Comp.Moved++;
            if (!loose || TerminatingOrDeleted(item))
                continue;

            stored.Add(GetNetEntity(item));
            positions.Add(GetNetCoordinates(position));
            angles.Add(angle);
        }

        if (moved)
            Audio.PlayPvs(storage.StorageInsertSound, bag, StoreSound);
        if (stored.Count > 0)
            RaiseNetworkEvent(new AnimateInsertingEntitiesEvent(GetNetEntity(bag), stored, positions, angles), Filter.Pvs(ent.Owner, entityManager: EntityManager));
    }

    private void Finish(Entity<WGReachRunComponent> ent)
    {
        if (ent.Comp.Full)
            Tell(ent, "wg-within-reach-no-room");
        else if (ent.Comp.Moved == 0)
            Tell(ent, ent.Comp.Place ? "wg-within-reach-cant-place" : "wg-within-reach-cant-store");

        RemComp<WGReachRunComponent>(ent);
    }
}
