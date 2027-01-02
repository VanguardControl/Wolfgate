using System.Numerics;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Mobs;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What the Shard's people make of one of theirs who lies there, down or dead, and of a member of the Choir who strikes one.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>Tiles from which one who lies there is seen, and found by whoever walks with shut eyes, and within which a visitor is taken to have done it.</summary>
    private const float SeesThem = 6f, StepsOn = 1.5f, Blames = 14f;

    /// <summary>Tiles from which beadles turn to look at a member of the Choir who strikes one of theirs.</summary>
    private const float Stares = 10f;

    /// <summary>What a beadle who lies there counts for with the garrison once somebody has found them.</summary>
    private const float Fallen = 5f;

    /// <summary>What is said over one of them, in <c>news.ftl</c>.</summary>
    private const int Finds = 3;

    private static readonly TimeSpan ToldEvery = TimeSpan.FromMinutes(1);

    [Dependency] private WGChoirSystem _choir = default!;

    /// <summary>Those of the Shard's people who are down or dead and haven't been found.</summary>
    private readonly List<EntityUid> _fallen = new();

    /// <summary>The members of the Choir the others have been told about, and until when that will do.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _struck = new();

    private void OnFell(MobStateChangedEvent args)
    {
        // Whoever dies of it later is on the list already, or has been found.
        if (args.NewMobState != MobState.Alive && args.OldMobState == MobState.Alive && TryComp<WGWatcherComponent>(args.Target, out var watcher)
            && !watcher.Found && !HasComp<WGHoundComponent>(args.Target))
            _fallen.Add(args.Target);
    }

    /// <summary>Whoever comes upon one of theirs who lies there stops and looks at the nearest visitor. Each is found once.</summary>
    private void Find(Entity<WGCathedralLandComponent> ground)
    {
        for (var i = _fallen.Count - 1; i >= 0; i--)
        {
            var body = _fallen[i];
            if (TerminatingOrDeleted(body) || _mobs.IsAlive(body) || !TryComp<WGWatcherComponent>(body, out var watcher))
            {
                _fallen.RemoveAt(i);
                continue;
            }

            if (Transform(body).MapUid != ground.Owner)
                continue;

            var at = _transform.GetWorldPosition(body);
            if (Finder(ground, body, at) is not { } finder)
                continue;

            _fallen.RemoveAt(i);
            watcher.Found = true;
            if (watcher.Beadle)
                _garrison.Noise(at, Fallen);

            // In the middle of a fight nobody stops for it.
            var fights = false;
            if (TryComp<WGTimetableWalkerComponent>(finder, out var walker))
            {
                fights = walker.Lost && _senses.InContact(finder);
                _table.Lose((finder, walker));
            }

            if (!fights)
            {
                Face(finder, body);
                if (!_stroke.HeldAt(finder))
                    _table.Say(finder, Loc.GetString($"wg-cathedral-found-{_random.Next(Finds) + 1}"));
            }

            (EntityUid Mob, WGCathedralVisitorComponent Comp)? nearest = null;
            var least = Blames;
            foreach (var (mob, visitor, spot) in _visitors)
            {
                var distance = (spot - at).Length();
                if (visitor.Hides == null && distance <= least)
                    (nearest, least) = ((mob, visitor), distance);
            }

            if (nearest is { } blamed)
                Raise(finder, (blamed.Mob, blamed.Comp), WGSuspicion.Found);
        }
    }

    /// <summary>The nearest of the Shard's people who sees one that lies there, or walks into them.</summary>
    private EntityUid? Finder(Entity<WGCathedralLandComponent> ground, EntityUid body, Vector2 at)
    {
        EntityUid? nearest = null;
        // Nobody comes upon one who has been put out of sight.
        var least = Math.Min(SeesThem, OutOfSight(body) ?? SeesThem);
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (uid == body || xform.MapUid != ground.Owner)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (distance > least || !_mobs.IsAlive(uid) || HasComp<WGHoundComponent>(uid) || IsShaken(uid)
                || distance > StepsOn && !watcher.Beadle && CompOrNull<WGPilgrimComponent>(uid)?.EyesOpen != true || !_senses.CanSeeEntity(uid, body, distance + 0.5f))
                continue;

            (nearest, least) = (uid, distance);
        }

        return nearest;
    }

    /// <summary>Nobody hunts one of the Choir for it. The beadles near them turn and look, and the others are told who it was.</summary>
    private void Stare(EntityUid hurt, EntityUid by)
    {
        var now = _timing.CurTime;
        var outside = _world.Outside(by);
        var (map, at) = (Transform(outside).MapUid, _transform.GetWorldPosition(outside));
        if (!_world.OnWorld(map))
            return;

        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (!watcher.Beadle || uid == hurt || xform.MapUid != map || HasComp<WGHoundComponent>(uid) || !_mobs.IsAlive(uid)
                || (_transform.GetWorldPosition(xform) - at).Length() > Stares || !_senses.CanSeeEntity(uid, outside, Stares + 0.5f))
                continue;

            _table.Stand(uid, now);
            Face(uid, outside);
        }

        if (_struck.TryGetValue(by, out var until) && now < until)
            return;

        _struck[by] = now + ToldEvery;
        foreach (var (session, mob, _) in _world.Present())
        {
            if (mob != by && _world.IsChoir(mob))
                _choir.Tell(session, Loc.GetString("wg-cathedral-choir-struck", ("name", Name(by))));
        }
    }
}
