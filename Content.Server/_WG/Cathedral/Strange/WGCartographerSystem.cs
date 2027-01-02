using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Rests;
using Content.Server._WG.Strangers;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On whoever sits at the crossroads with a map in their lap, and what they have sold.</summary>
[RegisterComponent, Access(typeof(WGCartographerSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCartographerComponent : Component
{
    /// <summary>Drift for the way to a Rest, to where the Shard rises next, to a relic, and out.</summary>
    [DataField]
    public float Rest = 40f, Rise = 60f, Relic = 30f, Out = 100f;

    /// <summary>Somebody has hurt them, and there is nothing on it.</summary>
    [ViewVariables]
    public bool Blank;

    /// <summary>What each has bought already.</summary>
    [ViewVariables]
    public readonly HashSet<(EntityUid Who, EntityUid What)> Sold = new();

    /// <summary>What lies about them.</summary>
    public readonly List<EntityUid> Things = new();

    /// <summary>When they last asked somebody who came by.</summary>
    public TimeSpan Asked;
}

/// <summary>The Cartographer sells directions for Drift: a Rest, the next rising, a relic or the way out.</summary>
public sealed partial class WGCartographerSystem : EntitySystem
{
    /// <summary>The nearest and farthest usable crossroads, in tiles from the road's start, and how far to its side they sit.</summary>
    private const int Nearest = 15, Farthest = 180;
    private const float Aside = 3.5f;

    /// <summary>Tiles from which they speak to somebody who comes by, and how often.</summary>
    private const float Speaks = 5f;

    private static readonly EntProtoId Body = "WGMobCartographer", Chart = "WGCathedralChartSold", Scroll = "WGCathedralScroll", Candle = "WGCathedralCandleHolder";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), AsksEvery = TimeSpan.FromSeconds(60);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGRelicSystem _relics = default!;
    [Dependency] private WGRestSystem _rests = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, ground => Sit(ground)));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCartographerComponent, WGStrangerNodeEvent>(OnTold);
        SubscribeLocalEvent<WGCartographerComponent, DamageChangedEvent>(OnHurt);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && _world.TryGetGround(out var ground))
            _chores.Add(ground.Value, land => Sit(land));
    }

    /// <summary>Sits one down at a crossroads, another each time, and takes the last one away.</summary>
    public EntityUid? Sit(Entity<WGCathedralLandComponent> ground)
    {
        var old = EntityQueryEnumerator<WGCartographerComponent>();
        while (old.MoveNext(out var uid, out var comp))
        {
            foreach (var thing in comp.Things)
            {
                // What somebody has taken is theirs.
                if (!TerminatingOrDeleted(thing) && Transform(thing).ParentUid == ground.Owner)
                    QueueDel(thing);
            }

            QueueDel(uid);
        }

        if (ground.Comp.Plan is not { } plan || !TryComp<WGTimetableComponent>(ground, out var table))
            return null;

        var places = Crossroads(plan).Where(place => _squads.IsClear(ground, ground.Comp.Origin + place.At)).ToList();
        if (places.Count == 0)
            return null;

        var (at, facing) = _random.Pick(places);
        var one = _table.MakePilgrim((ground, table), _random.Next(100000), new EntityCoordinates(ground, ground.Comp.Origin + at), Body);
        // They look at nothing but the map.
        RemComp<WGWatcherComponent>(one);
        // They stay where they are, whatever happens.
        if (TryComp<HTNComponent>(one, out var htn))
        {
            htn.SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            _npc.SleepNPC(one, htn);
        }

        _table.SetEyes(one, true);
        _table.Pose(one, true);
        _transform.SetLocalRotation(one, facing.ToWorldAngle());
        var things = EnsureComp<WGCartographerComponent>(one).Things;
        foreach (var (thing, off) in new[] { (Scroll, new Vector2(0.7f, 0.1f)), (Scroll, new Vector2(-0.6f, -0.35f)), (Candle, new Vector2(0.45f, -0.5f)) })
        {
            things.Add(SpawnAttachedTo(thing, new EntityCoordinates(ground, ground.Comp.Origin + at + off)));
        }

        return one;
    }

    /// <summary>Where a footpath meets a road, from the middle of the church: a place on the verge beside it, and the way to the road.</summary>
    public static List<(Vector2 At, Vector2 Facing)> Crossroads(WGCathedralPlan plan)
    {
        var found = new List<(Vector2, Vector2)>();
        var stands = plan.Fittings.Select(fitting => fitting.Tile).ToHashSet();
        foreach (var road in plan.Roads)
        {
            var last = -20;
            for (var i = Nearest; i < Math.Min(road.Line.Length - 20, Farthest); i++)
            {
                if (i - last < 20 || plan.LongRoad?.Road == road.Index)
                    continue;

                var along = Vector2.Normalize(road.Line[i + 1] - road.Line[i - 1]);
                foreach (var side in new[] { new Vector2(along.Y, -along.X), new Vector2(-along.Y, along.X) })
                {
                    if (plan.Cells.GetValueOrDefault(Tile(road.Line[i] + side * (Aside + 1.5f))) != WGCathedralCell.Path)
                        continue;

                    // Just past the corner, off the path itself.
                    for (var past = 2; past <= 5; past++)
                    {
                        var at = Tile(road.Line[i + past] + side * Aside);
                        if (plan.Cells.GetValueOrDefault(at) != WGCathedralCell.Verge || stands.Contains(at))
                            continue;

                        found.Add((at + new Vector2(0.5f, 0.5f), -side));
                        last = i;
                        break;
                    }

                    break;
                }
            }
        }

        return found;
    }

    private static Vector2i Tile(Vector2 at) => new((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y));

    private void OnHurt(Entity<WGCartographerComponent> ent, ref DamageChangedEvent args)
    {
        ent.Comp.Blank |= args.DamageIncreased;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var all = EntityQueryEnumerator<WGCartographerComponent, WGStrangerComponent>();
        while (all.MoveNext(out var uid, out var comp, out var stranger))
        {
            if (!_mobs.IsAlive(uid))
                continue;

            _table.Pose(uid, true);
            if (comp.Blank || stranger.Target != null || now < comp.Asked + AsksEvery || _feasts.On?.Mute == true || !_table.IsNear(uid, Speaks))
                continue;

            comp.Asked = now;
            _table.Say(uid, Loc.GetString("wg-cathedral-cartographer-asks"));
        }
    }

    private void OnTold(Entity<WGCartographerComponent> ent, ref WGStrangerNodeEvent args)
    {
        if (args.Node is not ("rest" or "rise" or "relic" or "out"))
            return;

        if (ent.Comp.Blank)
        {
            args.Line = Loc.GetString("wg-cathedral-cartographer-blank");
            return;
        }

        var (price, found) = args.Node switch
        {
            "rest" => (ent.Comp.Rest, RestFor(ent, args.User)),
            "rise" => (ent.Comp.Rise, NextRise()),
            "relic" => (ent.Comp.Relic, RelicFor(ent, args.User)),
            _ => (ent.Comp.Out, WayOut(ent)),
        };
        if (found is not { } sold)
        {
            args.Line = Loc.GetString($"wg-cathedral-cartographer-{args.Node}-none");
            return;
        }

        // The Choir have nothing in their heads that isn't hers, and pay nothing.
        var has = CompOrNull<WGDriftComponent>(args.User)?.Mind ?? 0f;
        // The way out costs all there is.
        if (_drift.CanDrift(args.User) && (has >= 100f || price < 100f && has + price > 100f))
        {
            args.Line = Loc.GetString("wg-cathedral-cartographer-full");
            return;
        }

        _drift.Add(args.User, price, WGDriftFlavour.Unmooring);
        if (sold.What is { } what)
            ent.Comp.Sold.Add((args.User, what));

        var chart = SpawnAtPosition(Chart, Transform(args.User).Coordinates);
        _paper.SetContent((chart, Comp<PaperComponent>(chart)), sold.Text);
        _hands.PickupOrDrop(args.User, chart);
        args.Line = Loc.GetString($"wg-cathedral-cartographer-{args.Node}");
        Log.Info($"{ToPrettyString(args.User)} has bought the way to a {args.Node}.");
    }

    /// <summary>A Rest of the Coda that somebody hasn't been told of yet, the nearest to the rift first.</summary>
    private (string Text, EntityUid? What)? RestFor(Entity<WGCartographerComponent> ent, EntityUid user)
    {
        if (!_world.TryGetWorld(out var world) || Transform(world.Value).MapUid is not { } coda)
            return null;

        var gate = _transform.GetWorldPosition(world.Value);
        var rests = _rests.RestsOn(coda, true).Where(rest => !ent.Comp.Sold.Contains((user, rest.Uid))).OrderBy(rest => (rest.Position - gate).LengthSquared()).ToList();
        return rests.Count == 0
            ? null
            : (Loc.GetString("wg-cathedral-chart-rest", ("x", (int) rests[0].Position.X), ("y", (int) rests[0].Position.Y)), rests[0].Uid);
    }

    private (string Text, EntityUid? What)? NextRise()
    {
        return _world.TryGetWorld(out var world) && _world.Foretell(world.Value) is { } at
            ? (Loc.GetString("wg-cathedral-chart-rise", ("x", (int) at.X), ("y", (int) at.Y)), null)
            : null;
    }

    /// <summary>One of the relics that lie where they belong.</summary>
    private (string Text, EntityUid? What)? RelicFor(Entity<WGCartographerComponent> ent, EntityUid user)
    {
        var lying = _relics.Lying().Where(relic => !ent.Comp.Sold.Contains((user, relic.Owner))).ToList();
        if (lying.Count == 0)
            return null;

        var one = _random.Pick(lying);
        var place = one.Comp.Chapel is { } chapel ? Loc.GetString("wg-cathedral-chart-chapel", ("chapel", Loc.GetString($"wg-cathedral-place-{chapel.ToString().ToLowerInvariant()}"))) : Loc.GetString("wg-cathedral-chart-church");
        return (Loc.GetString("wg-cathedral-chart-relic", ("relic", Name(one)), ("place", place)), one.Owner);
    }

    /// <summary>The torn chapel, from where they sit.</summary>
    private (string Text, EntityUid? What)? WayOut(EntityUid uid)
    {
        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan || !plan.Sites.Any(site => site.Kind == WGCathedralSiteKind.Torn))
            return null;

        var way = ground.Value.Comp.Origin + plan.Sites.First(site => site.Kind == WGCathedralSiteKind.Torn).Heart - _transform.GetWorldPosition(uid);
        return (Loc.GetString("wg-cathedral-chart-out", ("tiles", (int) way.Length()), ("side", Loc.GetString("wg-cathedral-side", ("side", way.ToWorldAngle().GetDir().ToString())))), null);
    }
}
