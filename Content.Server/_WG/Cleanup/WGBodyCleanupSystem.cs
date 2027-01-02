using System.Linq;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.WorldBudget;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Cleanup;
using Content.Shared.Buckle.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Projectiles;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cleanup;

/// <summary>
/// Turns the bodies of NPCs nobody came back for into remains that hold their gear. A body is some fifty entities with its
/// organs, and it rots for as long as it lies there.
/// </summary>
/// <remarks>By default it only logs what it would take (<see cref="WGFloorCleanupCVars.BodyDryRun"/>).</remarks>
public sealed partial class WGBodyCleanupSystem : EntitySystem
{
    [Dependency] private CleanupHelperSystem _cleanup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!;
    [Dependency] private WGWorldBudgetSystem _worldBudget = default!;

    /// <summary>What a person's body becomes, with gear on it and without.</summary>
    public static readonly EntProtoId PersonWithGear = "WGRemains";
    public static readonly EntProtoId Person = "SojournHumanRemains";

    /// <summary>The same for any other body.</summary>
    public static readonly EntProtoId AnimalWithGear = "WGRemainsAnimal";
    public static readonly EntProtoId Animal = "WGAnimalBones";

    private static readonly TimeSpan PassEvery = TimeSpan.FromSeconds(30);

    /// <summary>Time between two bodies taken, so that deleting them is spread out.</summary>
    private static readonly TimeSpan TakeEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a body that had to stay is left before it is looked at again.</summary>
    private static readonly TimeSpan JudgeAgainAfter = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan ReportEvery = TimeSpan.FromMinutes(10);

    /// <summary>What dies within this many ticks of being made was put there dead, and belongs to the place.</summary>
    private const uint MadeDeadTicks = 30;

    private readonly Queue<EntityUid> _due = new();
    private readonly WGCleanupTally _tally = new();
    private TimeSpan _nextPass;
    private TimeSpan _nextTake;
    private TimeSpan _nextReport;
    private float _minutes;
    private float _range;
    private bool _dryRun;

    /// <summary>Bodies taken since the server started, for tests and tuning.</summary>
    public int Taken { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGFloorCleanupCVars.BodyMinutes, value => _minutes = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.BodyRange, value => _range = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.BodyDryRun, OnDryRun, true);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGNpcBodyComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGNpcBodyComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>Looks at every body that is due on the next update; for tests and admins.</summary>
    public void PassNow()
    {
        _nextPass = TimeSpan.Zero;
        _nextTake = TimeSpan.Zero;
        var bodies = AllEntityQuery<WGNpcBodyComponent>();
        while (bodies.MoveNext(out var body))
        {
            body.NotBefore = TimeSpan.Zero;
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _due.Clear();
        _tally.Clear();
    }

    /// <summary>What was counted until now is logged for what it was.</summary>
    private void OnDryRun(bool dryRun)
    {
        if (dryRun != _dryRun)
            ReportTaken();

        _dryRun = dryRun;
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        var body = args.Target;
        if (args.NewMobState != MobState.Dead)
        {
            RemCompDeferred<WGNpcBodyComponent>(body);
            return;
        }

        if (TerminatingOrDeleted(body)
            || !IsNpc(body)
            || IsInHand(body)
            || _timing.CurTick.Value - MetaData(body).CreationTick.Value <= MadeDeadTicks)
            return;

        EnsureComp<WGNpcBodyComponent>(body).Died = _timing.CurTime;
    }

    /// <summary>
    /// Whether somebody has a body the moment it dies: stored, carried, or dragged by a player. Strapped down doesn't count,
    /// as crews die in their own chairs and only then slide off them.
    /// </summary>
    private bool IsInHand(EntityUid body)
    {
        var parent = Transform(body).ParentUid;
        if (IsHeldBy(parent) && CompOrNull<BuckleComponent>(body)?.BuckledTo != parent)
            return true;

        return TryComp<PullableComponent>(body, out var pullable) && HasComp<ActorComponent>(pullable.Puller);
    }

    /// <summary>Whether what something is attached to is more than a floor or open space.</summary>
    private bool IsHeldBy(EntityUid parent)
    {
        return parent.IsValid() && !HasComp<MapGridComponent>(parent) && !HasComp<MapComponent>(parent);
    }

    /// <summary>A body a player drags is theirs from then on. One an NPC drags isn't.</summary>
    private void OnPulled(Entity<WGNpcBodyComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner && HasComp<ActorComponent>(args.PullerUid))
            RemCompDeferred<WGNpcBodyComponent>(ent);
    }

    /// <summary>Carried, strapped down or stored, it is somebody's. It may drift onto another hull or into space by itself.</summary>
    private void OnParentChanged(Entity<WGNpcBodyComponent> ent, ref EntParentChangedMessage args)
    {
        if (IsHeldBy(args.Transform.ParentUid))
            RemCompDeferred<WGNpcBodyComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (!(_minutes > 0f))
        {
            _due.Clear();
            return;
        }

        if (_due.Count > 0)
        {
            if (now < _nextTake)
                return;

            var next = _due.Dequeue();
            if (TryComp<WGNpcBodyComponent>(next, out var due))
                Judge((next, due), now);

            return;
        }

        if (now < _nextPass)
            return;

        _nextPass = now + PassEvery;
        Report(now);
        FindMonoliths();

        // Not the paused ones: they cost no time, and go with what they lie on.
        var bodies = EntityQueryEnumerator<WGNpcBodyComponent>();
        while (bodies.MoveNext(out var uid, out var body))
        {
            if (IsDue(body, now))
                _due.Enqueue(uid);
        }
    }

    private bool IsDue(WGNpcBodyComponent body, TimeSpan now) => IsOld(body, now) && now >= body.NotBefore;

    /// <summary>Whether a body has lain for long enough, which takes less time while the server is busy.</summary>
    private bool IsOld(WGNpcBodyComponent body, TimeSpan now)
    {
        return (now - body.Died).TotalMinutes >= _minutes * _worldBudget.WaitShare;
    }

    private void Judge(Entity<WGNpcBodyComponent> ent, TimeSpan now)
    {
        // It may have been taken, or fallen asleep with its ship, since it was listed.
        if (TerminatingOrDeleted(ent) || Paused(ent) || !IsDue(ent, now))
            return;

        var gear = GearOf(ent);
        ent.Comp.NotBefore = now + JudgeAgainAfter;
        ent.Comp.Kept = KeepReason(ent, gear);
        if (ent.Comp.Kept != null)
            return;

        if (_dryRun)
        {
            if (!ent.Comp.Counted)
                _tally.Add(Prototype(ent)?.ID);

            ent.Comp.Counted = true;
            return;
        }

        _nextTake = now + TakeEvery;
        _tally.Add(Prototype(ent)?.ID);
        Taken++;
        Take(ent, gear, now - ent.Comp.Died);
    }

    /// <summary>Puts remains in a body's place, with everything it wore and held inside.</summary>
    private void Take(EntityUid body, List<EntityUid> gear, TimeSpan lain)
    {
        var where = Transform(body).Coordinates;
        if (TryComp<EmbeddedContainerComponent>(body, out var stuck))
        {
            foreach (var item in stuck.EmbeddedObjects.ToArray())
            {
                if (TryComp<EmbeddableProjectileComponent>(item, out var projectile))
                    _projectile.EmbedDetach(item, projectile);
            }
        }

        var person = IsPerson(body);
        EntityUid left;
        if (gear.Count == 0)
        {
            left = SpawnAttachedTo(person ? Person : Animal, where);
        }
        else
        {
            left = SpawnAttachedTo(person ? PersonWithGear : AnimalWithGear, where);
            var inside = _container.EnsureContainer<Container>(left, WGRemainsComponent.GearContainer);
            foreach (var item in gear)
            {
                // A helmet goes back to its suit when that comes off. What won't go in lies beside it, and isn't deleted with the body.
                if (!TerminatingOrDeleted(item) && Transform(item).ParentUid == body)
                    _container.InsertOrDrop(item, inside);
            }
        }

        _adminLog.Add(LogType.EntityDelete, LogImpact.Low,
            $"{ToPrettyString(body):body} lay dead for {lain.TotalMinutes:0} minutes and became {ToPrettyString(left):remains} with {gear.Count} things inside");
        QueueDel(body);
    }

    /// <summary>
    /// What a body wears and holds, without what can't be taken off it. Pockets come before the clothes they are in, which
    /// would drop what is in them.
    /// </summary>
    private List<EntityUid> GearOf(EntityUid body)
    {
        var gear = new List<EntityUid>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(body))
        {
            if (!HasComp<VirtualItemComponent>(item) && !HasComp<UnremoveableComponent>(item))
                gear.Add(item);
        }

        gear.Reverse();
        return gear;
    }

    /// <summary>Every ten minutes: what was taken or would have been, and why the rest stayed.</summary>
    private void Report(TimeSpan now)
    {
        if (now < _nextReport)
            return;

        _nextReport = now + ReportEvery;
        ReportTaken();
        var kept = new Dictionary<string, int>();
        var bodies = AllEntityQuery<WGNpcBodyComponent>();
        while (bodies.MoveNext(out var uid, out var body))
        {
            if (!IsOld(body, now))
                continue;

            var reason = Paused(uid) ? "asleep with what they lie on" : body.Kept;
            if (reason != null)
                kept[reason] = kept.GetValueOrDefault(reason) + 1;
        }

        if (kept.Count > 0)
            Log.Info("Bodies of NPCs dead for long that had to stay: " + string.Join("; ", kept.Select(pair => $"{pair.Value} {pair.Key}")));
    }

    private void ReportTaken()
    {
        if (_tally.Total > 0)
            Log.Info($"{(_dryRun ? "Dry run: would have turned" : "Turned")} {_tally.Total} bodies into remains since the last report: {_tally}.");

        _tally.Clear();
    }
}
