using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Prey;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Damage;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>
/// What comes up where a road is dark, and in the graveyards on the evening their dead walk: one of the Remade every so often
/// for as long as a visitor is there. It stays out of the light, and in its yard.
/// </summary>
public sealed partial class WGRoadLampSystem
{
    /// <summary>The most of them on the world at once.</summary>
    private const int MostUp = 4;

    /// <summary>The most tiles from a visitor at which one comes up, and from the middle of the road.</summary>
    private const float ComesTo = 26f, Beside = 7f;

    /// <summary>Tiles from such a place within which footing is looked for (<see cref="WGSquadSystem.Footing"/>).</summary>
    private const int Footing = 2;

    /// <summary>Tiles from everybody at which one that nobody is near is gone.</summary>
    private const float Gone = 40f;

    /// <summary>How long a road has to have been dark until the first comes, how long until each of the others, and how often one finds out where somebody is.</summary>
    private static readonly TimeSpan First = TimeSpan.FromSeconds(90), Then = TimeSpan.FromMinutes(3), FindsEvery = TimeSpan.FromSeconds(4);

    /// <summary>The same in a graveyard, from when somebody first comes into it.</summary>
    private static readonly TimeSpan YardFirst = TimeSpan.FromSeconds(15), YardThen = TimeSpan.FromSeconds(75);

    /// <summary>How long one goes for somebody in the light who has hurt it.</summary>
    private static readonly TimeSpan StungFor = TimeSpan.FromSeconds(15);

    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;

    private void InitializeDark()
    {
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
        SubscribeLocalEvent<WGOutOfTheDarkComponent, DamageChangedEvent>(OnStung);
    }

    /// <summary>Whether the dead are up in the graveyards tonight.</summary>
    private bool DeadWalk => _feasts.On?.DeadWalk == true;

    /// <summary>The road somebody is on in the dark, or tonight's graveyard. On the evening with no lamps that is all of every road.</summary>
    private WGStirredGround? PlaceOf(WGRoadLampsComponent lamps, Vector2 at)
    {
        if (DeadWalk && lamps.Yards.FirstOrDefault(one => one.Bounds.Contains(at)) is { } yard)
            return yard;

        return AllOut
            ? lamps.Roads.FirstOrDefault(road => road.Road.Line.Any(point => (point - at).LengthSquared() <= Wide * Wide))
            : DarkAt(lamps, at, Wide);
    }

    /// <summary>Whether something may still come up in a place.</summary>
    private bool IsStirred(WGStirredGround? place) => place is WGLitRoad road ? AllOut || road.Dark.Count > 0 : DeadWalk;

    /// <summary>Whether somebody is left alone wherever they are: they are down, or lie in a grave as the dead do, or hide in something else.</summary>
    private bool IsLetBe(EntityUid mob) => _cells.IsDown(mob) || _news.IsInHiding(mob);

    /// <summary>Looks after those that are up, and has another come where it is time.</summary>
    private void Stir(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGRoadLampsComponent lamps, TimeSpan now)
    {
        var up = new List<(Entity<WGOutOfTheDarkComponent> Ent, Vector2 At)>();
        var all = EntityQueryEnumerator<WGOutOfTheDarkComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var dark, out var xform))
        {
            if (!_mobs.IsAlive(uid))
            {
                RemCompDeferred<WGOutOfTheDarkComponent>(uid);
                continue;
            }

            var at = _transform.GetWorldPosition(xform) - layer.Centre;
            // Once the road is lit, or the evening over, it is gone as soon as nobody looks.
            if (xform.MapUid != ground.Owner || !_table.IsNear(uid, Gone) || !IsStirred(dark.Place) && _table.IsUnseen(at))
            {
                QueueDel(uid);
                continue;
            }

            // It carries nobody off and eats nobody: whoever is down is left lying.
            RemComp<WGRemadeTakesPreyComponent>(uid);
            up.Add(((uid, dark), at));
        }

        if (!DeadWalk && !lamps.Roads.Any(IsStirred))
            return;

        var there = new Dictionary<WGStirredGround, List<(EntityUid Mob, Vector2 At)>>();
        foreach (var (_, mob) in _world.Visitors())
        {
            if (!HasComp<WGCathedralVisitorComponent>(mob) || Transform(mob).MapUid != ground.Owner || IsLetBe(mob))
                continue;

            var at = _transform.GetWorldPosition(mob) - layer.Centre;
            if (PlaceOf(lamps, at) is { } place)
                there.GetOrNew(place).Add((mob, at));
        }

        foreach (var (ent, at) in up)
        {
            if (now < ent.Comp.Finds || ent.Comp.Place is not { } place || !there.TryGetValue(place, out var others))
                continue;

            ent.Comp.Finds = now + FindsEvery;
            var nearest = others.MinBy(one => (one.At - at).LengthSquared()).Mob;
            _senses.Report(ent, nearest, Transform(nearest).Coordinates, now, now + FindsEvery * 2, alert: true);
        }

        foreach (var (place, others) in there)
        {
            // In a graveyard, and on the evening with no lamps, the time runs from when somebody first set foot there.
            var (first, then) = place is WGDeadYard ? (YardFirst, YardThen) : (First, Then);
            if (place.Stirs == default)
                place.Stirs = now + first;
            if (now < place.Stirs || up.Count >= MostUp || up.Exists(one => one.Ent.Comp.Place == place)
                || Hole(ground, place, layer.Centre, others) is not { } hole || lamps.Comes.Count == 0 || !_table.Spend(ground))
                continue;

            place.Stirs = now + then;
            var uid = SpawnAttachedTo(_random.Pick(lamps.Comes), _squads.Footing(ground, layer.Centre + hole));
            var dark = EnsureComp<WGOutOfTheDarkComponent>(uid);
            dark.Place = place;
            // Only those with rules ask whom they may go for.
            EnsureComp<MobRulesComponent>(uid);
            up.Add(((uid, dark), hole));
            Log.Info($"{ToPrettyString(uid)} has come up {(place is WGLitRoad road ? $"on road {road.Road.Index}" : "in a graveyard")}.");
        }
    }

    /// <summary>A place out in the open to come up in that is near enough to a visitor and out of everybody's sight.</summary>
    private Vector2? Hole(EntityUid ground, WGStirredGround place, Vector2 centre, List<(EntityUid Mob, Vector2 At)> others)
    {
        foreach (var at in place is WGLitRoad road ? BesideRoad(road) : InYard((WGDeadYard) place, centre))
        {
            if (_table.IsUnseen(at) && others.Exists(one => (one.At - at).Length() <= ComesTo) && IsOpen(ground, at) && !_squads.IsUnderShip(ground, centre + at))
                return at;
        }

        return null;
    }

    /// <summary>A graveyard's open graves, and then anywhere behind its stones.</summary>
    private IEnumerable<Vector2> InYard(WGDeadYard yard, Vector2 centre)
    {
        var graves = EntityQueryEnumerator<WGOpenGraveComponent, TransformComponent>();
        while (graves.MoveNext(out _, out _, out var xform))
        {
            var at = _transform.GetWorldPosition(xform) - centre;
            if (yard.Bounds.Contains(at))
                yield return at;
        }

        for (var attempt = 0; attempt < 12; attempt++)
        {
            yield return _random.NextVector2Box(yard.Bounds.Left, yard.Bounds.Bottom, yard.Bounds.Right, yard.Bounds.Top);
        }
    }

    /// <summary>A dozen places beside the dark stretches of a road.</summary>
    private IEnumerable<Vector2> BesideRoad(WGLitRoad road)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var (from, to) = AllOut || road.Dark.Count == 0 ? (0, road.Road.Line.Length - 1) : _random.Pick(road.Dark);
            var point = _random.Next(from, to + 1);
            var way = road.Road.Line[Math.Min(point + 1, road.Road.Line.Length - 1)] - road.Road.Line[Math.Max(point - 1, 0)];
            if (way.LengthSquared() < 0.01f)
                continue;

            way = Vector2.Normalize(way);
            yield return road.Road.Line[point] + new Vector2(way.Y, -way.X) * (_random.Prob(0.5f) ? Beside : -Beside);
        }
    }

    /// <summary>Whether there is no roof over a place, measured from the church, or over any footing that would be found for it.</summary>
    private bool IsOpen(EntityUid ground, Vector2 at)
    {
        if (!TryComp<RoofComponent>(ground, out var roof) || !TryComp<MapGridComponent>(ground, out var grid) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return true;

        for (var x = -Footing; x <= Footing; x++)
        for (var y = -Footing; y <= Footing; y++)
        {
            if (_roofs.IsRooved((ground, grid, roof), (layer.Centre + at + new Vector2(x, y)).Floored()))
                return false;
        }

        return true;
    }

    /// <summary>It goes for nobody who is down, hides or stands in the light, unless they have hurt it from there.</summary>
    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        if (!TryComp<WGOutOfTheDarkComponent>(args.Mob, out var dark) || !TryGet(out var ground, out var lamps) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        if (IsLetBe(args.Target) || PlaceOf(lamps, _transform.GetWorldPosition(args.Target) - layer.Centre) == null
            && (!dark.Stung.TryGetValue(args.Target, out var until) || _timing.CurTime >= until))
            args.Rule(MobVerdict.Ignore);
    }

    private void OnStung(Entity<WGOutOfTheDarkComponent> ent, ref DamageChangedEvent args)
    {
        if (args is { DamageIncreased: true, Origin: { } by })
            ent.Comp.Stung[by] = _timing.CurTime + StungFor;
    }
}
