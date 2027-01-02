using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>The steeple's candles count down the time the world is up. Delaying the Chandler adds up to 15 minutes.</summary>
public sealed partial class WGChandlerSystem : EntitySystem
{
    /// <summary>Lines the Chandler has for whoever walks with them.</summary>
    private const int Lines = 9;

    /// <summary>Tiles from the steeple's middle that count as in it, on a deck and in the church.</summary>
    private const float OnDeck = 14f, InChurch = 44f;

    /// <summary>Tiles from where they stand at a candle at which they reach it, and within which somebody is with them.</summary>
    private const float Reaches = 1.2f, Beside = 5f;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), HoldFor = TimeSpan.FromSeconds(5);

    /// <summary>How long a candle waits for a missing Chandler, the pause before the next line, and how often they answer.</summary>
    private static readonly TimeSpan Waits = TimeSpan.FromSeconds(8), Pause = TimeSpan.FromSeconds(4), AnswerEvery = TimeSpan.FromSeconds(4);

    /// <summary>How long nobody has the pole once its bearer was stopped: once round the hand.</summary>
    private static readonly TimeSpan Without = TimeSpan.FromSeconds(WGCathedralBreath.Length * WGCathedralBreath.Round);

    private static readonly EntProtoId Pole = "WGChandlerPole";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next, _last;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        InitializeCandles();
        InitializeWalk();
    }

    /// <summary>Numbers the candles, from the highest window clockwise and down to the one before the altar.</summary>
    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        var land = ground.Comp;
        var steeple = EnsureComp<WGSteepleComponent>(ground);
        var storeys = new List<(EntityUid Uid, WGSteepleCandleComponent Candle, Vector2 At)>[WGSteepleClock.Candles / WGSteepleClock.Each];
        for (var i = 0; i < storeys.Length; i++)
        {
            storeys[i] = new List<(EntityUid, WGSteepleCandleComponent, Vector2)>();
        }

        var all = EntityQueryEnumerator<WGSteepleCandleComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var candle, out var xform))
        {
            for (var storey = 0; storey < storeys.Length; storey++)
            {
                if (xform.ParentUid == Floor(ground, storey))
                    storeys[storey].Add((uid, candle, _transform.GetWorldPosition(xform)));
            }
        }

        if (storeys.Any(storey => storey.Count != WGSteepleClock.Each))
        {
            Log.Error($"The steeple has {string.Join(", ", storeys.Select(storey => storey.Count))} candles from the crossing up, and not {WGSteepleClock.Each} to each.");
            return;
        }

        var stairs = WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Stair).ToList();
        var altar = WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Altar).Select(At).FirstOrDefault();
        for (var storey = 0; storey < storeys.Length; storey++)
        {
            var middle = storeys[storey].Aggregate(Vector2.Zero, (sum, one) => sum + one.At) / WGSteepleClock.Each;
            var up = stairs.Where(stair => stair.Storey == storey).Select(At).OrderBy(at => (at - middle).LengthSquared()).FirstOrDefault(middle);
            steeple.Stairs.Add(up);

            // From where somebody who comes down steps off the stair; in the church so that the last is the altar's.
            var first = storey == 0 ? Clockwise(altar - middle) + 0.01f : Clockwise(up - middle);
            var floor = Floor(ground, storey);
            foreach (var (uid, candle, at) in storeys[storey].OrderByDescending(one => (Clockwise(one.At - middle) - first + MathF.Tau * 2f) % MathF.Tau))
            {
                candle.Number = steeple.Places.Count + 1;
                steeple.Places.Add(new WGSteeplePlace
                {
                    Storey = storey,
                    At = Transform(uid).Coordinates,
                    Stand = _squads.Footing(floor, at + Vector2.Normalize(middle - at)),
                    Lit = candle.Lit ? MetaData(uid).EntityPrototype!.ID : candle.Other,
                    Out = candle.Lit ? candle.Other : MetaData(uid).EntityPrototype!.ID,
                    Uid = uid,
                    IsLit = candle.Lit,
                });
            }
        }

        if (_world.TryGetWorld(out var world))
            Begin(world.Value, steeple);
    }

    /// <summary>The angle of a way from north, clockwise.</summary>
    private static float Clockwise(Vector2 way) => MathF.Atan2(way.X, way.Y);

    /// <summary>What a storey of the steeple stands on.</summary>
    private static EntityUid Floor(Entity<WGCathedralLandComponent> ground, int storey)
    {
        return storey == 0 ? ground.Owner : ground.Comp.Decks.GetValueOrDefault(storey);
    }

    private Vector2 At(WGCathedralPost place)
    {
        return _transform.ToMapCoordinates(_maps.GridTileToLocal(place.Grid, Comp<MapGridComponent>(place.Grid), place.Tile)).Position;
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (TryGet(out _, out var steeple))
            Begin(args.World, steeple);
    }

    /// <summary>Sets the count going down as it rises, or up again as it sinks.</summary>
    private void Begin(Entity<WGCathedralWorldComponent> world, WGSteepleComponent steeple)
    {
        var up = world.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking;
        if (up == steeple.Burns && steeple.Every > TimeSpan.Zero)
            return;

        steeple.Burns = up;
        steeple.Won = TimeSpan.Zero;
        steeple.First = world.Comp.Sinks;
        steeple.Since = up ? world.Comp.Rose : _timing.CurTime;
        steeple.Every = up ? (world.Comp.Sinks - world.Comp.Rose) / WGSteepleClock.Candles : LookEvery;
        steeple.Wrong.Clear();
        steeple.Rights = null;
        steeple.Told.Clear();
        steeple.Burning = up ? WGSteepleClock.Candles : 0;
        SetRight(steeple);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        var passed = now - _last;
        _last = now;
        if (TryGet(out var ground, out var steeple) && IsWhole(steeple) && _world.TryGetWorld(out var world))
            Step(ground, steeple, world.Value, now, passed);
    }

    /// <summary>Whether it has all its candles, and a deck under each of them.</summary>
    private bool IsWhole(WGSteepleComponent steeple)
    {
        return steeple.Places.Count == WGSteepleClock.Candles && steeple.Places.All(place => place.At.IsValid(EntityManager));
    }

    private void Step(Entity<WGCathedralLandComponent> ground, WGSteepleComponent steeple, Entity<WGCathedralWorldComponent> world, TimeSpan now, TimeSpan passed)
    {
        if (steeple.Back is { } back && now >= back)
            steeple.Back = null;

        // As long as they are kept from it, the end waits for them.
        var late = Late(steeple, world.Comp, now);
        if (steeple.Burns && world.Comp.Phase == WGCathedralPhase.Up && (late || steeple.Back != null || steeple.Rights != null) && steeple.Won < WGSteepleClock.Most)
        {
            var won = steeple.Won + passed;
            steeple.Won = won < WGSteepleClock.Most ? won : WGSteepleClock.Most;
            _world.Stretch(world, steeple.First + steeple.Won);
        }

        var target = Due(steeple, world.Comp, now, TimeSpan.Zero);
        Walk(ground, steeple, target, now);
        PutRight(steeple, now);
        if (target == steeple.Burning)
            return;

        // Whoever has the pole has a moment to get there; without them it goes out all the same.
        var number = steeple.Burns ? steeple.Burning : steeple.Burning + 1;
        var there = Working(steeple) is { } chandler && _transform.InRange(Transform(chandler).Coordinates, steeple.Places[number - 1].Stand, Reaches);
        if (!there && Working(steeple) != null && Due(steeple, world.Comp, now, Waits) == steeple.Burning)
            return;

        steeple.Burning += steeple.Burns ? -1 : 1;
        SetRight(steeple, number);
        if (there)
            Count(steeple, now);

        // Nobody sees the rest go.
        if (Working(steeple) == null && !steeple.Places.Any(place => _table.Seen(_transform.ToMapCoordinates(place.At), OnDeck)))
        {
            steeple.Burning = target;
            SetRight(steeple);
        }
    }

    /// <summary>The highest number that should be lit, as it was so long ago.</summary>
    private static int Due(WGSteepleComponent steeple, WGCathedralWorldComponent world, TimeSpan now, TimeSpan ago)
    {
        if (!steeple.Burns)
            return world.Phase == WGCathedralPhase.Under ? Math.Max(steeple.Burning, WGSteepleClock.Rekindled(now - ago, steeple.Since, world.Next)) : WGSteepleClock.Candles;

        // Sent back before its time, it has less than its candles say.
        var ends = steeple.First + steeple.Won;
        return Math.Min(steeple.Burning, WGSteepleClock.Burning(now - ago, world.Sinks < ends ? world.Sinks : ends, steeple.Every));
    }

    /// <summary>How many there are still to do.</summary>
    private static int Left(WGSteepleComponent steeple)
    {
        return steeple.Burns ? steeple.Burning : WGSteepleClock.Candles - steeple.Burning;
    }

    /// <summary>Whoever has the pole and isn't stopped.</summary>
    private EntityUid? Working(WGSteepleComponent steeple)
    {
        return steeple.Chandler is { } uid && CompOrNull<WGChandlerComponent>(uid)?.State == WGKeeping.Keeps ? uid : null;
    }

    /// <summary>They say how many are left, and something more to whoever has come with them from the last.</summary>
    private void Count(WGSteepleComponent steeple, TimeSpan now)
    {
        if (Working(steeple) is not { } chandler || Left(steeple) == 0)
            return;

        if (Has(chandler))
        {
            _popup.PopupEntity(Number(Left(steeple)), chandler, chandler);
            return;
        }

        _table.Say(chandler, Number(Left(steeple)));
        var here = _world.Visitors().Where(visitor => !_world.Belongs(visitor.Mob) && !HasComp<GhostComponent>(visitor.Mob)
            && _transform.InRange(Transform(visitor.Mob).Coordinates, Transform(chandler).Coordinates, Beside)).Select(visitor => visitor.Mob).ToList();
        if (here.Any(steeple.With.Contains))
            steeple.Tells = now + Pause;
        steeple.With.Clear();
        steeple.With.UnionWith(here);
    }

    private string Number(int number) => Loc.GetString($"wg-cathedral-chandler-number-{number}");

    /// <summary>The steeple, once it stands.</summary>
    private bool TryGet(out Entity<WGCathedralLandComponent> ground, out WGSteepleComponent steeple)
    {
        steeple = default!;
        ground = default;
        if (!_world.TryGetGround(out var found) || !TryComp<WGSteepleComponent>(found, out var comp))
            return false;

        (ground, steeple) = (found.Value, comp);
        return true;
    }
}
