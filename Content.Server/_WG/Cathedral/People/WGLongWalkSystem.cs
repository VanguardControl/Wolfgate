using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.People;

/// <summary>On somebody who walks to a place on the Shard that is too far off for the pathfinder.</summary>
[RegisterComponent, Access(typeof(WGLongWalkSystem))]
public sealed partial class WGLongWalkComponent : Component
{
    /// <summary>The points still to go to, the last of them the place itself, on the map they walk on.</summary>
    [ViewVariables]
    public Queue<Vector2> Way = new();

    /// <summary>How near to the last of them is there.</summary>
    [ViewVariables]
    public float Range;

    /// <summary>How often they have stopped short of the next one.</summary>
    [ViewVariables]
    public int Stopped;

    /// <summary>Whether they have been told to walk yet.</summary>
    [ViewVariables]
    public bool Started;
}

/// <summary>
/// Walks people across the Shard. The pathfinder gives up after some 30 tiles, so the way is found on the plan, by the
/// roads where there are any, and walked a few tiles at a time.
/// </summary>
public sealed partial class WGLongWalkSystem : EntitySystem
{
    /// <summary>Whose command it is that they walk by.</summary>
    public const string Issuer = "long-walk";

    /// <summary>Tiles from one point of a way to the next, and from a point at which they go on to the next.</summary>
    private const int Leg = 8;
    private const float Passes = 3f;

    /// <summary>Tiles that are looked at for a way, at the most, and how often they may stop short of a point before it is given up.</summary>
    private const int Looks = 20000, Tries = 3;

    /// <summary>What it costs to cross bare ground, which may have something growing on it, and to go near a hull.</summary>
    private const int Wild = 30, ByAHull = 120;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5);

    private static readonly (Vector2i Step, int Length)[] Steps =
    {
        (new Vector2i(1, 0), 10), (new Vector2i(-1, 0), 10), (new Vector2i(0, 1), 10), (new Vector2i(0, -1), 10),
        (new Vector2i(1, 1), 14), (new Vector2i(1, -1), 14), (new Vector2i(-1, 1), 14), (new Vector2i(-1, -1), 14),
    };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <summary>Sends somebody to a place on the map they are on. They keep off <paramref name="hull"/> on the way.</summary>
    public void Send(EntityUid uid, Vector2 to, float range, Box2? hull = null)
    {
        var walk = EnsureComp<WGLongWalkComponent>(uid);
        (walk.Range, walk.Stopped, walk.Started) = (range, 0, false);
        walk.Way.Clear();
        if (_world.TryGetGround(out var ground) && ground.Value.Comp.Plan is { } plan && Transform(uid).MapUid == ground.Value.Owner)
        {
            var origin = ground.Value.Comp.Origin;
            foreach (var point in Find(plan, _transform.GetWorldPosition(uid) - origin, to - origin, hull?.Translated(-origin)))
            {
                walk.Way.Enqueue(origin + point);
            }
        }

        walk.Way.Enqueue(to);
        GoOn((uid, walk));
    }

    /// <summary>Has somebody walk no further.</summary>
    public void Stop(EntityUid uid)
    {
        RemComp<WGLongWalkComponent>(uid);
        _commands.Clear(uid, Issuer);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Every;
        var all = EntityQueryEnumerator<WGLongWalkComponent>();
        while (all.MoveNext(out var uid, out var walk))
        {
            GoOn((uid, walk));
        }
    }

    private void GoOn(Entity<WGLongWalkComponent> ent)
    {
        // Somebody else has told them something since.
        var told = _commands.TryGetCommand(ent, out _, out var issuer);
        if (!_mobs.IsAlive(ent) || told && issuer != Issuer && ent.Comp.Started || Transform(ent).MapUid is not { } map)
        {
            RemCompDeferred<WGLongWalkComponent>(ent);
            return;
        }

        var at = _transform.GetWorldPosition(ent);
        var way = ent.Comp.Way;
        var passed = false;
        while (way.Count > 1 && (way.Peek() - at).Length() < Passes)
        {
            way.Dequeue();
            passed = true;
        }

        if (passed)
            ent.Comp.Stopped = 0;
        else if (told && ent.Comp.Started)
            return;

        if (way.Count == 1 && (way.Peek() - at).Length() <= ent.Comp.Range || !passed && ent.Comp.Started && ++ent.Comp.Stopped > Tries && !Skip(ent))
        {
            RemCompDeferred<WGLongWalkComponent>(ent);
            return;
        }

        ent.Comp.Started = true;
        var next = new EntityCoordinates(map, Vector2.Transform(way.Peek(), _transform.GetInvWorldMatrix(map)));
        _commands.Command(ent, MobCommand.Retreat(next, way.Count > 1 ? Passes / 2f : ent.Comp.Range, issuer: Issuer, priority: MobCommand.Encounter));
    }

    /// <summary>Gives up a point they can't get to and makes for the one after it, if there is one.</summary>
    private static bool Skip(Entity<WGLongWalkComponent> ent)
    {
        if (ent.Comp.Way.Count < 2)
            return false;

        ent.Comp.Way.Dequeue();
        ent.Comp.Stopped = 0;
        return true;
    }

    /// <summary>The cheapest way over a plan from one place to another, without its ends. Empty if they are near or there is none.</summary>
    public static List<Vector2> Find(WGCathedralPlan plan, Vector2 from, Vector2 to, Box2? hull = null)
    {
        var points = new List<Vector2>();
        var (start, goal) = (from.Floored(), to.Floored());
        var cost = new Dictionary<Vector2i, int> { [start] = 0 };
        var before = new Dictionary<Vector2i, Vector2i>();
        var queue = new PriorityQueue<(Vector2i Tile, int Spent), int>();
        queue.Enqueue((start, 0), 0);
        while (queue.TryDequeue(out var next, out _) && cost.Count < Looks)
        {
            var (tile, spent) = next;
            if (tile == goal)
                break;

            if (spent > cost[tile])
                continue;

            foreach (var (step, length) in Steps)
            {
                var beside = tile + step;
                if (beside != goal && (Ground(beside) == 0 || step.X != 0 && step.Y != 0 && (Ground(tile + new Vector2i(step.X, 0)) == 0 || Ground(tile + new Vector2i(0, step.Y)) == 0)))
                    continue;

                var total = spent + length * Math.Max(10, Ground(beside));
                if (cost.TryGetValue(beside, out var known) && known <= total)
                    continue;

                cost[beside] = total;
                before[beside] = tile;
                var (x, y) = (Math.Abs(goal.X - beside.X), Math.Abs(goal.Y - beside.Y));
                // Twice the least it can still cost: a way that is good enough is found much sooner.
                queue.Enqueue((beside, total), total + 200 * Math.Max(x, y) + 80 * Math.Min(x, y));
            }
        }

        if (!before.ContainsKey(goal))
            return points;

        var steps = 0;
        for (var tile = goal; tile != start; tile = before[tile])
        {
            if (steps++ % Leg == 0 && steps > 1)
                points.Add(tile + new Vector2(0.5f, 0.5f));
        }

        points.Reverse();
        return points;

        int Ground(Vector2i tile)
        {
            var ground = plan.Cells.TryGetValue(tile, out var cell) ? WGTimetableBuilder.Cost(cell) : Wild;
            return ground > 0 && hull?.Contains(tile + new Vector2(0.5f, 0.5f)) == true ? ByAHull : ground;
        }
    }
}
