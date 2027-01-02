using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>The lamps by the roads. Anybody can put one out, and no beadle walks on where four in a row are dark.</summary>
public sealed partial class WGRoadLampSystem : EntitySystem
{
    /// <summary>Lamps in a row that have to be out for that stretch of the road to be dark.</summary>
    public const int InARow = 4;

    /// <summary>
    /// Tiles from the middle of a dark stretch within which it is dark, by how many it goes on past its last lamps, and how
    /// far from the church's end of a road it begins at the least: the ring has lamps of its own.
    /// </summary>
    private const float Wide = 7f;
    private const int Past = 2, Crossing = 8;

    /// <summary>Tiles from the middle of a road that a patrol walks at most, and how far from the dark it stops.</summary>
    private const float OnRoad = 3f;
    private const int StopsShort = 4;

    /// <summary>Tiles from where a patrol waits at which its round has come back to it.</summary>
    private const float Rejoins = 4f;

    /// <summary>What the beadles say as they stop, in <c>lamps.ftl</c>.</summary>
    private const int Halts = 3;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), Turning = TimeSpan.FromSeconds(1);

    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGHandLampComponent, BreakageEventArgs>(OnBroken);
        SubscribeLocalEvent<WGHandLampComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGHandLampComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGHandLampComponent, InteractUsingEvent>(OnUsing);
        SubscribeLocalEvent<WGHandLampComponent, WGTurnLampDoAfterEvent>(OnTurned);
        InitializeRound();
        InitializeDark();
    }

    /// <summary>Finds out which road each lamp stands by.</summary>
    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        if (ground.Comp.Plan is not { Roads.Length: > 0 } plan)
            return;

        var standing = new Dictionary<Vector2i, EntityUid>();
        var all = EntityQueryEnumerator<WGHandLampComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == ground.Owner)
                standing[xform.LocalPosition.Floored() - ground.Comp.Origin] = uid;
        }

        var lamps = EnsureComp<WGRoadLampsComponent>(ground);
        lamps.Roads = plan.Roads.Select(road => new WGLitRoad { Road = road }).ToArray();
        lamps.Yards = plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Yard)
            .Select(site => new WGDeadYard { Bounds = new Box2(site.Bounds.BottomLeft, site.Bounds.TopRight) }).ToArray();
        foreach (var road in lamps.Roads)
        {
            foreach (var tile in road.Road.Lamps)
            {
                if (standing.Remove(tile, out var lamp))
                    road.Row.Add((lamp, Point(road.Road, tile)));
            }
        }

        foreach (var (tile, lamp) in standing)
        {
            lamps.Roads.MinBy(road => (road.Road.Line[Point(road.Road, tile)] - tile).LengthSquared())!.Others.Add(lamp);
        }
    }

    /// <summary>The point of a road's middle nearest to a tile.</summary>
    private static int Point(WGCathedralRoad road, Vector2 at)
    {
        return Enumerable.Range(0, road.Line.Length).MinBy(i => (road.Line[i] - at).LengthSquared());
    }

    private bool TryGet(out Entity<WGTimetableComponent> ground, out WGRoadLampsComponent lamps)
    {
        ground = default;
        lamps = default!;
        if (!_table.TryGetTable(out var found) || !TryComp<WGRoadLampsComponent>(found, out var comp) || comp.Roads.Length == 0)
            return false;

        (ground, lamps) = (found.Value, comp);
        return true;
    }

    /// <summary>Whether every lamp on the world is out for the evening.</summary>
    private bool AllOut => _feasts.On?.Dark == true;

    /// <summary>Whether a lamp has something to burn: those that run off a ship's cell go out with the Slipway.</summary>
    private bool Runs(EntityUid lamp)
    {
        return _chapels.Kept(WGCathedralChapelKind.Slipway) || !TryComp<WGCathedralLayerComponent>(Transform(lamp).MapUid, out var layer)
            || !WGHandLampComponent.OnACell(Transform(lamp).LocalPosition.Floored(), layer);
    }

    private bool IsOut(EntityUid lamp) => !TryComp<WGHandLampComponent>(lamp, out var comp) || comp.Out || !Runs(lamp);

    /// <summary>Whether somebody with a light could light it.</summary>
    private bool Waits(EntityUid lamp) => TryComp<WGHandLampComponent>(lamp, out var comp) && comp is { Out: true, Broken: false } && Runs(lamp);

    /// <summary>Whether a place, from the middle of the church, is on a stretch of road whose lamps are out.</summary>
    public bool IsDark(Vector2 at) => TryGet(out _, out var lamps) && DarkAt(lamps, at, Wide) != null;

    /// <summary>The road whose dark stretch a place is on.</summary>
    private static WGLitRoad? DarkAt(WGRoadLampsComponent lamps, Vector2 at, float wide, int early = 0)
    {
        foreach (var road in lamps.Roads)
        {
            foreach (var (from, to) in road.Dark)
            {
                var last = Math.Min(road.Road.Line.Length - 1, to + early);
                for (var i = Math.Max(0, from - early); i <= last; i++)
                {
                    if ((road.Road.Line[i] - at).LengthSquared() <= wide * wide)
                        return road;
                }
            }
        }

        return null;
    }

    /// <summary>Works out anew where the roads are dark.</summary>
    private void Reckon(WGRoadLampsComponent lamps)
    {
        var now = _timing.CurTime;
        foreach (var road in lamps.Roads)
        {
            var was = road.Dark.Count;
            road.Dark.Clear();
            var first = -1;
            for (var i = 0; i <= road.Row.Count; i++)
            {
                if (i < road.Row.Count && IsOut(road.Row[i].Lamp))
                {
                    if (first < 0)
                        first = i;
                    continue;
                }

                if (first >= 0 && i - first >= InARow)
                    road.Dark.Add((Math.Max(Crossing, road.Row[first].At - Past), Math.Min(road.Road.Line.Length - 1, road.Row[i - 1].At + Past)));
                first = -1;
            }

            if (was == 0 && road.Dark.Count > 0)
                road.Stirs = now + First;

            var all = Lamps(road).ToList();
            road.Worn = all.Any(lamp => TryComp<WGHandLampComponent>(lamp, out var comp) && comp.Out);
            road.Since = all.Any(Waits) ? road.Since ?? now : null;
        }

        lamps.Inside.Clear();
    }

    private static IEnumerable<EntityUid> Lamps(WGLitRoad road) => road.Row.Select(one => one.Lamp).Concat(road.Others);

    /// <summary>Puts a lamp out, or lights it.</summary>
    public void Set(Entity<WGHandLampComponent> ent, bool lit)
    {
        if (ent.Comp.Out != lit)
            return;

        ent.Comp.Out = !lit;
        Dirty(ent);
        if (TryComp<WGRoadLampsComponent>(Transform(ent).MapUid, out var lamps))
            Reckon(lamps);
    }

    private void OnHand(Entity<WGHandLampComponent> ent, ref InteractHandEvent args)
    {
        if (!args.Handled && !AllOut && !IsOut(ent))
            args.Handled = Turn(ent, args.User, null);
    }

    private void OnUsing(Entity<WGHandLampComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !AllOut && !IsOut(ent))
            return;

        var hot = new IsHotEvent();
        RaiseLocalEvent(args.Used, hot);
        if (!hot.IsHot)
            return;

        args.Handled = true;
        if (AllOut || !Waits(ent))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-lamp-wont"), ent, args.User);
        else
            Turn(ent, args.User, args.Used);
    }

    /// <summary>Has somebody turn a lamp down, or hold a light to it.</summary>
    private bool Turn(EntityUid lamp, EntityUid user, EntityUid? with)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Turning, new WGTurnLampDoAfterEvent(), lamp, lamp, with)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnTurned(Entity<WGHandLampComponent> ent, ref WGTurnLampDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var lit = args.Used != null;
        if (AllOut || lit != IsOut(ent) || lit && !Waits(ent))
            return;

        Set(ent, lit);
        var dark = !lit && TryComp<WGRoadLampsComponent>(Transform(ent).MapUid, out var lamps)
                        && lamps.Roads.Any(road => road.Row.Exists(one => one.Lamp == ent.Owner && road.Dark.Exists(part => one.At >= part.From && one.At <= part.To)));
        _popup.PopupEntity(Loc.GetString(lit ? "wg-cathedral-lamp-lights" : dark ? "wg-cathedral-lamp-dark" : "wg-cathedral-lamp-turned"), ent, args.User);
        // Whoever stands near sees who it was.
        if (!lit)
            _news.Heard(args.User, WGSuspicion.Word, WGSuspicion.WordReach);
    }

    /// <summary>The glass is gone. It is mended while the world is under, and not before.</summary>
    private void OnBroken(Entity<WGHandLampComponent> ent, ref BreakageEventArgs args)
    {
        ent.Comp.Broken = true;
        Set(ent, false);
        if (TryComp<WGRoadLampsComponent>(Transform(ent).MapUid, out var lamps))
            Reckon(lamps);
    }

    private void OnExamined(Entity<WGHandLampComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString(ent.Comp.Broken ? "wg-cathedral-lamp-broken"
                : AllOut ? "wg-cathedral-lamp-feast"
                : !Runs(ent) ? "wg-cathedral-lamp-cell"
                : ent.Comp.Out ? "wg-cathedral-lamp-out" : "wg-cathedral-lamp-lit"));
    }

    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Chapel.Kind == WGCathedralChapelKind.Slipway && TryGet(out _, out var lamps))
            Reckon(lamps);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (!TryGet(out var ground, out var lamps) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        if (_world.TryGetWorld(out var world) && world.Value.Comp.Phase == WGCathedralPhase.Under)
            Mend(lamps);
        else
            SendOut(ground, layer, lamps, now);

        SeeToThem(ground, layer, lamps, now);
        MindRounds(ground, lamps, now);
        Stir(ground, layer, lamps, now);
    }

    /// <summary>While the world is under, one lamp after another is mended where nobody sees it.</summary>
    private void Mend(WGRoadLampsComponent lamps)
    {
        foreach (var road in lamps.Roads)
        {
            if (!road.Worn)
                continue;

            foreach (var lamp in Lamps(road))
            {
                if (!TryComp<WGHandLampComponent>(lamp, out var comp) || !comp.Out || _table.Seen(_transform.GetMapCoordinates(lamp), WGTimetableSystem.Near))
                    continue;

                if (comp.Broken && TryComp<DamageableComponent>(lamp, out var damage))
                    _damage.SetAllDamage(lamp, damage, 0);
                comp.Broken = false;
                Set((lamp, comp), true);
                return;
            }
        }
    }

    /// <summary>Has each squad whose round comes to a dark stretch stand there until the round leads back to it.</summary>
    private void MindRounds(Entity<WGTimetableComponent> ground, WGRoadLampsComponent lamps, TimeSpan now)
    {
        if (ground.Comp.Waits.Count == 0 && !lamps.Roads.Any(road => road.Dark.Count > 0))
            return;

        for (var squad = 0; squad < ground.Comp.Mustered; squad++)
        {
            // By the road itself: where they go round a ship they are off it, and would walk past the dark.
            var at = WGTimetableSystem.OnRound(ground, squad, now, drawn: true);
            var dark = DarkAt(lamps, at, OnRoad, StopsShort) != null;
            if (WGTimetableSystem.WaitsAt(ground, squad, drawn: true) is { } waits)
            {
                // With the lamps lit and nobody there to see it they needn't wait for their round.
                if (!dark && ((at - waits).Length() < Rejoins || DarkAt(lamps, waits, OnRoad, StopsShort + Past) == null && !IsSeen(ground, squad, now)))
                    _table.Wait(ground, squad, false);
            }
            else if (dark && !lamps.Inside.GetValueOrDefault(squad, true))
            {
                _table.Wait(ground, squad, true);
                if (ground.Comp.Bodies[ground.Comp.Table!.LineOf(squad)] is { } lead && TryComp<WGTimetableWalkerComponent>(lead, out var walker) && !walker.Lost
                    && _table.IsNear(lead, WGSuspicion.BlowReach))
                    _table.Say(lead, Loc.GetString($"wg-cathedral-beadle-dark-{_random.Next(Halts) + 1}"));
            }
            else
                lamps.Inside[squad] = dark;
        }
    }

    /// <summary>Whether anybody is near the place where a squad waits, or where it would be if it didn't.</summary>
    private bool IsSeen(WGTimetableComponent table, int squad, TimeSpan now)
    {
        return WGTimetableSystem.WaitsAt(table, squad) is { } waits && _table.Nearest(waits) <= WGTimetableSystem.Far
               || _table.Nearest(WGTimetableSystem.OnRound(table, squad, now)) <= WGTimetableSystem.Far;
    }
}
