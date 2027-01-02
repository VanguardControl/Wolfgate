using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>A bench on which one of the Shard's people sits asleep, and who that is.</summary>
[RegisterComponent, Access(typeof(WGDozerSystem), Other = AccessPermissions.Read)]
public sealed partial class WGDozerSeatComponent : Component
{
    [ViewVariables]
    public EntityUid? Who;
}

/// <summary>One who sits asleep.</summary>
[RegisterComponent, Access(typeof(WGDozerSystem))]
public sealed partial class WGDozerComponent : Component
{
    /// <summary>How near a player had to be for them to think, before they fell asleep.</summary>
    public float? SleepRange;
}

/// <summary>Two sit asleep in the Vestry. Whoever makes a noise near them wakes them: they ask who's there, a squad comes to look, and they go home.</summary>
public sealed partial class WGDozerSystem : EntitySystem
{
    /// <summary>What their asking counts for with the squads, and the lines they have for it in <c>rooms.ftl</c>.</summary>
    private const float Asks = 5f;
    private const int Lines = 3;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly List<EntityUid> _wake = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralHeardEvent>(OnHeard);
        SubscribeLocalEvent<WGDozerComponent, SleepStateChangedEvent>(OnWoke);
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args) => Fill();

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Up)
            Fill();
    }

    /// <summary>Has somebody else sit down and fall asleep wherever nobody does any more.</summary>
    private void Fill()
    {
        if (!_world.TryGetGround(out var ground))
            return;

        var seats = EntityQueryEnumerator<WGDozerSeatComponent, TransformComponent>();
        while (seats.MoveNext(out var uid, out var seat, out var xform))
        {
            var place = (uid, seat);
            if (xform.MapUid == ground.Value.Owner)
                _chores.Add(ground.Value, land => Fill(land, place));
        }
    }

    private void Fill(EntityUid ground, Entity<WGDozerSeatComponent> seat)
    {
        if (TerminatingOrDeleted(seat) || HasComp<WGDozerComponent>(seat.Comp.Who) || !TryComp<WGTimetableComponent>(ground, out var table))
            return;

        var body = _table.MakePilgrim((ground, table), _random.Next(100000), Transform(seat).Coordinates);
        _table.SetEyes(body, false);
        var dozer = EnsureComp<WGDozerComponent>(body);
        seat.Comp.Who = body;
        if (TryComp<HTNComponent>(body, out var htn))
        {
            dozer.SleepRange = htn.SleepPlayerCheckRangeOverride;
            htn.SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            _npc.SleepNPC(body, htn);
        }

        _buckle.TryBuckle(body, body, seat, popup: false);
        _sleeping.TrySleeping(body);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent>();
        while (visitors.MoveNext(out var uid, out var visitor))
        {
            var (reach, rate) = WGSuspicion.Heard(visitor.Conduct);
            if (rate > 0f)
                Wake(uid, reach);
        }
    }

    private void OnHeard(ref WGCathedralHeardEvent args) => Wake(args.Mob, args.Reach);

    /// <summary>Wakes those who are near enough to hear somebody.</summary>
    private void Wake(EntityUid mob, float reach)
    {
        _wake.Clear();
        var map = Transform(mob).MapUid;
        var at = _transform.GetWorldPosition(mob);
        var dozers = EntityQueryEnumerator<WGDozerComponent, TransformComponent>();
        while (dozers.MoveNext(out var uid, out _, out var xform))
        {
            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (xform.MapUid == map && distance <= reach && _news.Hears(uid, mob, distance, reach))
                _wake.Add(uid);
        }

        foreach (var uid in _wake)
        {
            _sleeping.TryWaking(uid);
        }
    }

    private void OnWoke(Entity<WGDozerComponent> ent, ref SleepStateChangedEvent args)
    {
        if (args.FellAsleep)
            return;

        var htn = CompOrNull<HTNComponent>(ent);
        if (htn != null)
            htn.SleepPlayerCheckRangeOverride = ent.Comp.SleepRange;
        RemCompDeferred<WGDozerComponent>(ent);
        // The dead wake too, and stay where they are.
        if (!_mobs.IsAlive(ent))
            return;

        _buckle.Unbuckle(ent.Owner, null);
        if (htn != null)
            _npc.WakeNPC(ent, htn);
        _table.Say(ent, Loc.GetString($"wg-cathedral-vestry-wakes-{_random.Next(Lines) + 1}"));
        _garrison.Noise(_transform.GetWorldPosition(ent), Asks);
        _dissenters.WalkOff(ent);
    }
}
