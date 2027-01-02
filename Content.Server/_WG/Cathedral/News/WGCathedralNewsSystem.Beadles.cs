using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Returned;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a beadle says to somebody who runs and to one of its own with open eyes, and where a runner cries that there is one awake.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>What a beadle makes of somebody who runs before it says anything, and tiles from it at which it has a pilgrim shut their eyes.</summary>
    private const float SaysSlow = 10f, SoothesFrom = 4f;

    /// <summary>How often a runner says where, tiles from a chapel's middle at which it is by that, and from a road's at which it is on that.</summary>
    private const float SaysWhere = 0.7f, ByChapel = 24f, OnRoad = 10f;

    /// <summary>How long it is until somebody is told the same again.</summary>
    private static readonly TimeSpan SaysAgain = TimeSpan.FromMinutes(2);

    /// <summary>Until when each of those who were told to shut their eyes isn't told again.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _soothed = new();

    /// <summary>A beadle says something to a visitor who runs, before it comes to a challenge.</summary>
    private void Hurry(EntityUid beadle, WGCathedralVisitorComponent visitor, TimeSpan now)
    {
        if (now < visitor.Hurries || _feasts.On?.Mute == true)
            return;

        visitor.Hurries = now + SaysAgain;
        _table.Say(beadle, Loc.GetString("wg-cathedral-beadle-hurry"));
    }

    /// <summary>A beadle who comes by one of its own with open eyes has them shut again. What they wondered about was nothing.</summary>
    private void Soothe(EntityUid ground, TimeSpan now)
    {
        if (_stroke.Held || _alarm.Rung || _feasts.On?.Mute == true || CompOrNull<WGTimetableComponent>(ground)?.Awake == true)
            return;

        foreach (var (told, until) in _soothed)
        {
            if (now >= until)
                _soothed.Remove(told);
        }

        var pilgrims = EntityQueryEnumerator<WGPilgrimComponent, TransformComponent>();
        while (pilgrims.MoveNext(out var uid, out var pilgrim, out var xform))
        {
            if (!pilgrim.EyesOpen || xform.MapUid != ground || _soothed.ContainsKey(uid) || !_mobs.IsAlive(uid) || !MayBeSoothed(uid) || Beside(uid, ground) is not { } beadle)
                continue;

            _soothed[uid] = now + SaysAgain;
            Face(beadle, uid);
            _table.Say(beadle, Loc.GetString("wg-cathedral-beadle-nothing"));
            if (!TryComp<WGWatcherComponent>(uid, out var watcher))
                continue;

            watcher.Pointed.Clear();
            foreach (var (visitor, value) in watcher.Known.ToArray())
            {
                watcher.Known[visitor] = Math.Min(value, WGSuspicion.Settled - 1f);
            }

            // Those who came back see to their own.
            if (HasComp<WGTimetableWalkerComponent>(uid))
                _table.SetEyes(uid, false);
        }
    }

    /// <summary>Somebody who walks the roads, or came back and plays at it. Not one who has cause to be awake, nor so soon after a blast.</summary>
    private bool MayBeSoothed(EntityUid uid)
    {
        if (HasComp<WGCathedralReturnedComponent>(uid))
            return !_world.IsChoir(uid);

        return TryComp<WGTimetableWalkerComponent>(uid, out var walker) && walker.Squad < 0 && !walker.Led && walker.Troubled <= _timing.CurTime
               && !HasComp<WGRunnerComponent>(uid) && !_procession.Woken(uid)
               && CompOrNull<WGWatcherComponent>(uid)?.Known.Values.Any(value => value >= WGSuspicion.Hunted) != true;
    }

    /// <summary>A beadle near somebody who has nobody to hunt.</summary>
    private EntityUid? Beside(EntityUid uid, EntityUid ground)
    {
        var at = _transform.GetWorldPosition(uid);
        var beadles = EntityQueryEnumerator<WGWatcherComponent, WGTimetableWalkerComponent, TransformComponent>();
        while (beadles.MoveNext(out var beadle, out var watcher, out var walker, out var xform))
        {
            if (watcher.Beadle && walker.Squad >= 0 && !WGCathedralTimetable.IsPack(walker.Squad) && xform.MapUid == ground && _mobs.IsAlive(beadle)
                && (_transform.GetWorldPosition(xform) - at).Length() <= SoothesFrom && watcher.Known.Values.All(value => value < WGSuspicion.Stranger)
                && _senses.CanSeeEntity(beadle, uid, SoothesFrom + 0.5f))
                return beadle;
        }

        return null;
    }

    /// <summary>What a runner cries. More often than not it says where, if that has a name.</summary>
    private string Cry(EntityCoordinates saw)
    {
        if (_random.Prob(SaysWhere) && TryComp<WGCathedralLayerComponent>(saw.EntityId, out var layer) && CompOrNull<WGCathedralLandComponent>(saw.EntityId)?.Plan is { } plan
            && CryAt(plan, saw.Position - layer.Centre) is { } where)
            return where;

        return Loc.GetString($"wg-cathedral-runner-{_random.Next(Cries) + 1}");
    }

    /// <summary>The cry for a place, from the middle of the church. Null for one that isn't near anything.</summary>
    public string? CryAt(WGCathedralPlan plan, Vector2 at)
    {
        foreach (var chapel in plan.Chapels)
        {
            if ((at - chapel.Centre).Length() < ByChapel)
                return Loc.GetString("wg-cathedral-runner-chapel", ("chapel", NameOf(chapel.Kind)));
        }

        if (at.Length() < WGCathedralPlanner.RingRadius)
            return Loc.GetString("wg-cathedral-runner-yard");

        // A road is called after the chapel it goes to.
        foreach (var chapel in plan.Chapels)
        {
            if (plan.Roads[chapel.Road].Line.Any(point => (point - at).LengthSquared() < OnRoad * OnRoad))
                return Loc.GetString("wg-cathedral-runner-road", ("road", NameOf(chapel.Kind)));
        }

        return null;
    }

    /// <summary>What a chapel is called.</summary>
    public string NameOf(WGCathedralChapelKind kind) => Loc.GetString($"wg-cathedral-place-{kind.ToString().ToLowerInvariant()}");
}
