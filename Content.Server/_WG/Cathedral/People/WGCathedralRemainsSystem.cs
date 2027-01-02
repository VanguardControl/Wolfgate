using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Remade.Betrayal;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Body.Components;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Lattice;
using Content.Shared.Fluids.Components;
using Content.Shared.Ghost;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Storage;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.People;

/// <summary>On what is left of the Shard's own people: their dead, what these had, whoever got up from them, and what was spilt there.</summary>
[RegisterComponent, Access(typeof(WGCathedralRemainsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralRemainsComponent : Component
{
    /// <summary>When it came to lie there, or for one who walks about, when a visitor was last near.</summary>
    [ViewVariables]
    public TimeSpan Since;
}

/// <summary>
/// Takes away what is left of the Shard's own people where nobody sees it go: their dead, what fell from them and what was spilt after a while, and
/// whoever got up from them once no visitor has been near for some time. A player's body stays, and so does whatever somebody has picked up.
/// </summary>
public sealed partial class WGCathedralRemainsSystem : EntitySystem
{
    /// <summary>The most bodies and the most things that go in one look, and how many times as many on the stroke.</summary>
    private const int Bodies = 3, Things = 12, OnTheStroke = 4;

    /// <summary>The most on somebody's screen that are looked at on one stroke, to see whether anybody looks at them.</summary>
    private const int Looks = 40;

    /// <summary>Tiles from every visitor at which one who got up again is there for nobody.</summary>
    private const float Alone = 40f;

    /// <summary>Ticks after somebody was made in which what they have on them was made too.</summary>
    private const uint Slack = 1;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2), SpillsEvery = TimeSpan.FromSeconds(10);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly List<(EntityUid Uid, TimeSpan Since)> _dead = new(), _things = new();

    /// <summary>Where every visitor is, whichever level they are on: from a storey or a ship they see what lies below.</summary>
    private readonly List<(EntityUid Uid, Vector2 At)> _viewers = new();
    private TimeSpan _next, _nextSpills;
    private double _t;

    /// <summary>How many walk about who got up from the Shard's own dead.</summary>
    public int Up { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnState);
        SubscribeLocalEvent<WGRemadeRisenEvent>(OnRisen);
        SubscribeLocalEvent<WGWatcherComponent, BeingGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGWatcherComponent, DidUnequipHandEvent>(OnLetFall);
        SubscribeLocalEvent<WGCathedralRemainsComponent, EntGotInsertedIntoContainerMessage>(OnPutAway);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (!rang && now < _next)
            return;

        _next = now + LookEvery;
        Up = 0;
        if (!_world.TryGetGround(out _))
            return;

        _viewers.Clear();
        foreach (var (_, mob, outside) in _world.Present())
        {
            if (!HasComp<GhostComponent>(mob))
                _viewers.Add((outside, _transform.GetWorldPosition(outside)));
        }

        NoteSpills(now);
        Look(_world.Rules, now, rang);
    }

    /// <summary>Goes through everything that is left of them, and takes away some of what nobody needs.</summary>
    private void Look(WGCathedralPrototype rules, TimeSpan now, bool rang)
    {
        _dead.Clear();
        _things.Clear();
        // Those in a part of the world that sleeps as well.
        var all = AllEntityQuery<WGCathedralRemainsComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var remains, out var xform))
        {
            if (TerminatingOrDeleted(uid) || !_world.OnWorld(xform.MapUid))
                continue;

            // Not in a container or a bed, nor aboard a ship.
            var loose = xform.ParentUid == xform.GridUid && _world.IsAshore(xform);
            if (TryComp<MobStateComponent>(uid, out var state) && !_mobs.IsDead(uid, state))
            {
                Up++;
                if (!loose || IsNear(_transform.GetWorldPosition(xform)))
                    remains.Since = now;
                else if (now - remains.Since >= rules.RisenRoam)
                    QueueDel(uid);
            }
            else if (!loose || IsKept(uid))
                remains.Since = now;
            else
                (state == null ? _things : _dead).Add((uid, remains.Since));
        }

        var (times, looks) = rang ? (OnTheStroke, Looks) : (1, 0);
        Take(_dead, Math.Max(0, _dead.Count - rules.MostDead), Bodies * times, now - rules.DeadLie, ref looks);
        Take(_things, 0, Things * times, now - rules.DeadLie, ref looks);
    }

    /// <summary>
    /// Takes away what has lain there since before a time, the oldest first, and some that haven't if there are too many. It goes where it is on nobody's
    /// screen or, for as many as may be looked at, where nobody looks at it.
    /// </summary>
    private void Take(List<(EntityUid Uid, TimeSpan Since)> left, int early, int most, TimeSpan before, ref int looks)
    {
        left.Sort((one, other) => one.Since.CompareTo(other.Since));
        for (var i = 0; i < left.Count && most > 0; i++)
        {
            var (uid, since) = left[i];
            if (i >= early && since > before)
                return;

            if (!IsUnseen(_transform.GetWorldPosition(uid)) && (looks-- <= 0 || _eyes.On(uid)))
                continue;

            LeaveOthers(uid);
            QueueDel(uid);
            most--;
        }
    }

    private bool IsUnseen(Vector2 at) => _viewers.TrueForAll(one => _eyes.IsUnseen(one.Uid, at - one.At));

    private bool IsNear(Vector2 at) => _viewers.Exists(one => (one.At - at).LengthSquared() <= Alone * Alone);

    /// <summary>Whether something has a hold on what lies there: a hand, the shroud or a turned Charnel House.</summary>
    private bool IsKept(EntityUid uid)
    {
        return CompOrNull<PullableComponent>(uid)?.BeingPulled == true || HasComp<WGKeptDeadComponent>(uid) || HasComp<WGShroudedComponent>(uid);
    }

    /// <summary>What was on one of them, or in a bag of theirs, and was never theirs stays where they lay.</summary>
    private void LeaveOthers(EntityUid left)
    {
        Empty(left, left);
        foreach (var item in _inventory.GetHandOrInventoryEntities(left).ToArray())
        {
            if (HasComp<WGCathedralRemainsComponent>(item))
                Empty(item, left);
            else if (!HasComp<VirtualItemComponent>(item))
                _transform.DropNextTo(item, left);
        }
    }

    /// <summary>Takes what a bag wasn't made with out of it, and out of any bag in there.</summary>
    private void Empty(EntityUid bag, EntityUid at)
    {
        if (!TryComp<StorageComponent>(bag, out var storage))
            return;

        foreach (var item in storage.Container.ContainedEntities.ToArray())
        {
            if (IsOf(bag, item))
                Empty(item, at);
            else
                _transform.DropNextTo(item, at);
        }
    }

    /// <summary>Notes what has been spilt on the Shard since the last time, indoors too. It is never mopped up there.</summary>
    private void NoteSpills(TimeSpan now)
    {
        if (now < _nextSpills)
            return;

        _nextSpills = now + SpillsEvery;
        var puddles = AllEntityQuery<PuddleComponent, TransformComponent>();
        while (puddles.MoveNext(out var uid, out _, out var xform))
        {
            if (!HasComp<WGCathedralRemainsComponent>(uid) && !TerminatingOrDeleted(uid) && _world.OnWorld(xform.MapUid) && _world.IsAshore(xform))
                Mark(uid);
        }
    }

    private void OnState(MobStateChangedEvent args)
    {
        var uid = args.Target;
        if (args.NewMobState == MobState.Dead)
        {
            if (!IsTheirs(uid))
                return;

            Mark(uid);
            foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
            {
                if (IsOf(uid, item))
                    Mark(item);
            }
        }
        else if (args.OldMobState == MobState.Dead && TryComp<WGCathedralRemainsComponent>(uid, out var remains))
        {
            // One of the Remade may get up by itself. Anybody else has somebody to thank for it.
            if (HasComp<WGRemadeComponent>(uid))
                remains.Since = _timing.CurTime;
            else
                RemCompDeferred<WGCathedralRemainsComponent>(uid);
        }
    }

    /// <summary>Who gets up from one of their dead is as little missed as they were.</summary>
    private void OnRisen(ref WGRemadeRisenEvent args)
    {
        if (HasComp<WGCathedralRemainsComponent>(args.Corpse))
            Mark(args.Remade);
    }

    private void OnGibbed(Entity<WGWatcherComponent> ent, ref BeingGibbedEvent args)
    {
        if (!IsTheirs(ent))
            return;

        foreach (var part in args.GibbedParts)
        {
            if (IsOf(ent, part))
                Mark(part);
        }
    }

    /// <summary>They let go of what they hold as they go down. Whoever gets up takes it back.</summary>
    private void OnLetFall(Entity<WGWatcherComponent> ent, ref DidUnequipHandEvent args)
    {
        if (!TerminatingOrDeleted(ent) && IsTheirs(ent) && IsOf(ent, args.Unequipped) && !HasComp<VirtualItemComponent>(args.Unequipped))
            Mark(args.Unequipped);
    }

    /// <summary>What somebody has picked up is theirs from then on. A body stays what it is, wherever it is put.</summary>
    private void OnPutAway(Entity<WGCathedralRemainsComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (!HasComp<MobStateComponent>(ent) && !HasComp<WGCathedralRemainsComponent>(args.Container.Owner))
            RemCompDeferred<WGCathedralRemainsComponent>(ent);
    }

    /// <summary>Whether somebody is one of the Shard's own, or of the Remade there, and nobody in particular: no player, nobody's pet and no keeper of a chapel.</summary>
    private bool IsTheirs(EntityUid uid)
    {
        if (!_world.OnWorld(Transform(uid).MapUid) || _pews.WasPlayer(uid) || HasComp<WGCathedralReturnedComponent>(uid) || HasComp<WGChoirMemberComponent>(uid))
            return false;

        return HasComp<WGRemadeComponent>(uid) || HasComp<WGWatcherComponent>(uid) && !HasComp<WGCathedralKeeperComponent>(uid)
            && CompOrNull<WGHoundComponent>(uid) is not ({ Taken: true } or { Mood: WGHoundMood.With });
    }

    /// <summary>Whether a thing was made with somebody. What they were given since isn't theirs to take along, and nor is a relic.</summary>
    private bool IsOf(EntityUid body, EntityUid thing)
    {
        if (TerminatingOrDeleted(thing) || HasComp<WGRelicComponent>(thing))
            return false;

        var (born, made) = (MetaData(body).CreationTick.Value, MetaData(thing).CreationTick.Value);
        return made >= born && made <= born + Slack;
    }

    /// <summary>Has something go a while after it came to lie there, if nobody has picked it up by then.</summary>
    public void Mark(EntityUid uid)
    {
        EnsureComp<WGCathedralRemainsComponent>(uid).Since = _timing.CurTime;
    }
}
