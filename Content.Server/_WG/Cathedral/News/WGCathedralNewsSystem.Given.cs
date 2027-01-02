using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Steeple;
using Content.Server._WG.Numob;
using Content.Server.Stack;
using Content.Shared.Bed.Sleep;
using Content.Shared.Ghost;
using Content.Shared.Jittering;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a visitor can do about one of the Shard's people without a sound: give them something, or stand in their way.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>Tiles ahead of somebody within which whoever stands there is in their way, and seconds of it until a runner gives up.</summary>
    private const float Ahead = 1.4f, GivesUp = 2f;

    /// <summary>How somebody shakes who was stopped.</summary>
    private const float Shakes = 2f, ShakesEvery = 3f;

    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private StackSystem _stacks = default!;

    private void InitializeGiven()
    {
        // Whoever keeps a chapel, the candles or the lamps stops what they do for it, and those systems see to that.
        SubscribeLocalEvent<MobOfferEvent>(OnOffer, after: new[] { typeof(WGCathedralKeeperSystem), typeof(WGChandlerSystem), typeof(WGRoadLampSystem) });
        SubscribeLocalEvent<WGRunnerComponent, ComponentShutdown>((uid, _, _) => _stroke.Block(uid, false));
    }

    /// <summary>They take one thing from each visitor, and think the better of them. One who was running to tell of somebody forgets it.</summary>
    private void OnOffer(ref MobOfferEvent args)
    {
        if (args.Handled || !TryComp<WGWatcherComponent>(args.Mob, out var watcher) || !TryComp<WGCathedralVisitorComponent>(args.Giver, out var visitor)
            || !_whitelist.IsWhitelistPass(watcher.Takes, args.Item) || watcher.Beadle && Suspicion(args.Mob, args.Giver) >= WGSuspicion.Hunted)
            return;

        // On the evening of alms they take anything, and WGCathedralFeastSystem sees to that.
        if (!watcher.Beadle && _feasts.On?.Gifts.Count > 0)
            return;

        args.Handled = true;
        if (watcher.Given.Contains(args.Giver) || !Takes(args.Mob, args.Item))
        {
            _popup.PopupEntity(Loc.GetString(watcher.Given.Contains(args.Giver) ? "wg-cathedral-given-before" : "wg-cathedral-given-full"), args.Mob, args.Giver);
            return;
        }

        watcher.Given.Add(args.Giver);
        if (TryComp<WGRunnerComponent>(args.Mob, out var tell))
        {
            if (TryComp<WGCathedralVisitorComponent>(tell.Visitor, out var told))
                Raise(args.Mob, (tell.Visitor, told), -WGSuspicion.Most);
            RemCompDeferred<WGRunnerComponent>(args.Mob);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-given-runner"), args.Mob, args.Giver, PopupType.Medium);
            return;
        }

        if (watcher.Beadle)
            _garrison.Soften(args.Mob, (args.Giver, visitor), WGSuspicion.Given);
        else
            Raise(args.Mob, (args.Giver, visitor), WGSuspicion.Given);
        _popup.PopupEntity(Loc.GetString(watcher.Beadle ? "wg-cathedral-given-beadle" : "wg-cathedral-given"), args.Mob, args.Giver);
    }

    /// <summary>Puts something into a free hand of somebody's: of a stack only one.</summary>
    private bool Takes(EntityUid mob, EntityUid item)
    {
        if (!_hands.TryGetEmptyHand(mob, out _))
            return false;

        if (TryComp<StackComponent>(item, out var stack) && stack.Count > 1 && _stacks.Split(item, 1, Transform(mob).Coordinates, stack) is { } one)
            item = one;
        return _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
    }

    /// <summary>The visitor who stands right in front of one of the Shard's people.</summary>
    public EntityUid? InTheWay(EntityUid mob)
    {
        var xform = Transform(mob);
        var (at, faces) = _transform.GetWorldPositionRotation(xform);
        foreach (var (_, visitor) in _world.Visitors())
        {
            var other = Transform(visitor);
            if (other.MapUid != xform.MapUid)
                continue;

            var off = _transform.GetWorldPosition(other) - at;
            var distance = off.Length();
            if (distance <= Ahead && Vector2.Dot(off, faces.ToWorldVec()) > distance * 0.5f && !HasComp<GhostComponent>(visitor)
                && _mobs.IsAlive(visitor) && !_standing.IsDown(visitor) && !_world.Belongs(visitor) && !IsInHiding(visitor))
                return visitor;
        }

        return null;
    }

    /// <summary>A runner stops for whoever stands in their way, and after a while of it gives up. Whether they have.</summary>
    private bool Stopped(Entity<WGRunnerComponent> ent, float frameTime)
    {
        var by = InTheWay(ent);
        _stroke.Block(ent, by != null);
        ent.Comp.Blocked = Math.Max(0f, ent.Comp.Blocked + (by != null ? frameTime : -frameTime * 0.5f));
        if (by is not { } visitor || ent.Comp.Blocked < GivesUp)
            return false;

        GiveUp(ent, visitor);
        return true;
    }

    /// <summary>One who was stopped sits down where they are, and says nothing of it to anybody.</summary>
    private void GiveUp(Entity<WGRunnerComponent> ent, EntityUid by)
    {
        RemCompDeferred<WGRunnerComponent>(ent);
        EnsureComp<WGShakenComponent>(ent).Until = _timing.CurTime + Shaken;
        if (TryComp<WGTimetableWalkerComponent>(ent, out var walker))
            _table.Trouble((ent, walker), Shaken);
        _jobs.DropPlan(ent);
        _table.Pose(ent, true);
        _jitter.DoJitter(ent, Shaken, true, Shakes, ShakesEvery);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-runner-held"), ent, by);
    }

    /// <summary>Whether somebody minds nothing now: they still sit where they were stopped, or they are asleep.</summary>
    private bool IsShaken(EntityUid uid)
    {
        return HasComp<SleepingComponent>(uid) || TryComp<WGShakenComponent>(uid, out var shaken) && _timing.CurTime < shaken.Until;
    }
}
