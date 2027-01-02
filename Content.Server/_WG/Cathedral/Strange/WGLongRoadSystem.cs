using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On a visitor who is on the Long Road.</summary>
[RegisterComponent, Access(typeof(WGLongRoadSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGOnLongRoadComponent : Component
{
    /// <summary>They have been in the middle of it, and haven't walked out.</summary>
    [ViewVariables]
    public bool In;

    /// <summary>How often it has begun again for them, and whether it lets them by: they stood still on a stroke.</summary>
    [ViewVariables]
    public int Turns;

    [ViewVariables]
    public bool Passes;
}

/// <summary>Has one stretch of one road begin again for whoever runs on it, whichever way they run. Walk, and it ends.</summary>
public sealed partial class WGLongRoadSystem : EntitySystem
{
    /// <summary>Turns after which something is said to them, and after which they are told.</summary>
    private const int Notices = 6, Told = 20;

    /// <summary>Tiles from where they would come out within which nobody may be.</summary>
    private const float Clear = 3f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGNoEdgeSystem _edge = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan?.LongRoad is not { } road || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        // It is the Cells that keep it.
        var keeps = _chapels.Kept(WGCathedralChapelKind.Cells);
        var third = new Vector2(road.Third.X, road.Third.Y);
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent, TransformComponent>();
        while (visitors.MoveNext(out var uid, out var visitor, out var xform))
        {
            var (along, off) = WGLongRoad.Where(_transform.GetWorldPosition(xform) - layer.Centre, third, WGCathedralPlanner.LongRoadFrom);
            if (xform.GridUid != ground.Value.Owner || off > WGLongRoad.Half || along < 0f || along > third.Length() * 3f)
            {
                RemComp<WGOnLongRoadComponent>(uid);
                continue;
            }

            var on = EnsureComp<WGOnLongRoadComponent>(uid);
            var runs = (visitor.Conduct & WGConduct.Runs) != 0;
            if (_stroke.Held && !runs)
                on.Passes = true;

            on.In = keeps && !on.Passes && !visitor.Quiet && WGLongRoad.Holds(on.In, runs, along, third.Length());
            var turn = on.In && runs ? WGLongRoad.Turn(along, third.Length()) : 0;
            if (turn == 0 || !Move((uid, on), third * turn))
                continue;

            if (++on.Turns == Notices)
                _world.Show(uid, Loc.GetString("wg-cathedral-road-same"));
            else if (on.Turns == Told)
                _world.Show(uid, Loc.GetString("wg-cathedral-road-walk"));
        }
    }

    /// <summary>Puts somebody down one third of the stretch from where they are, with what they ride and lead. Never on top of anybody, or in a ship.</summary>
    private bool Move(Entity<WGOnLongRoadComponent> ent, Vector2 by)
    {
        if (Transform(ent).MapUid is not { } map)
            return false;

        var to = _transform.GetWorldPosition(ent) + by;
        if (_maps.TryFindGridAt(new MapCoordinates(to, Transform(ent).MapID), out var grid, out _) && grid != map)
            return false;

        var together = _edge.Together(ent, map);
        foreach (var (_, _, other) in _world.Present())
        {
            if (other != ent.Owner && !(_edge.TryGetOutermost(other, map, out var whole) && together.Contains(whole)) && Transform(other).MapUid == Transform(ent).MapUid && (_transform.GetWorldPosition(other) - to).Length() < Clear)
                return false;
        }

        foreach (var one in together)
        {
            _edge.Shift(one, by);
        }

        return together.Count > 0;
    }
}
