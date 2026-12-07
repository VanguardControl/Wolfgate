using System.Numerics;
using Content.Shared.Ghost;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.ThrowSweep;

public sealed partial class WGThrowSweepSystem
{
    /// <summary>How near a grid must be, in metres, to a player in space to be swept for them; two can't close more in a step.</summary>
    private const float GridReach = 4f;

    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    /// <summary>Where each player was before the step, as seen from a grid they could meet a wall of.</summary>
    private readonly List<(EntityUid Uid, EntityUid Grid, Vector2 LocalStart)> _players = new();

    private List<Entity<MapGridComponent>> _nearGrids = new();

    private void TrackPlayers()
    {
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var player, out _, out var playerXform))
        {
            if (playerXform.MapUid is not { } map || _ghostQuery.HasComp(player))
                continue;

            // What carries them moves them: a mech, a vehicle's saddle.
            var uid = player;
            var xform = playerXform;
            while (xform.ParentUid.IsValid() && xform.ParentUid != map && xform.ParentUid != xform.GridUid)
            {
                uid = xform.ParentUid;
                xform = Transform(uid);
            }

            // One asleep counts: a crash wakes and throws its crew later in the same step.
            if (!_physicsQuery.TryComp(uid, out var body) || body.BodyType == BodyType.Static || !body.CanCollide)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (xform.GridUid is { } grid)
            {
                _players.Add((uid, grid, Vector2.Transform(position, _transform.GetInvWorldMatrix(grid))));
                continue;
            }

            _nearGrids.Clear();
            _map.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(position, new Vector2(GridReach * 2)), ref _nearGrids,
                approx: true, includeMap: false);
            foreach (var near in _nearGrids)
            {
                _players.Add((uid, near.Owner, Vector2.Transform(position, _transform.GetInvWorldMatrix(near.Owner))));
            }
        }
    }

    private void SweepPlayers(float frameTime)
    {
        foreach (var (uid, grid, localStart) in _players)
        {
            if (TerminatingOrDeleted(uid)
                || TerminatingOrDeleted(grid)
                || !TryComp(uid, out TransformComponent? xform)
                || xform.MapID == MapId.Nullspace
                || xform.MapID != Transform(grid).MapID)
                continue;

            // Both ends as the grid sees them, so it doesn't matter which of the two moved.
            var start = Vector2.Transform(localStart, _transform.GetWorldMatrix(grid));
            var end = _transform.GetWorldPosition(xform);
            var travel = end - start;
            var distance = travel.Length();
            if (distance <= _sweepSpeed * frameTime)
                continue;

            if (!_physicsQuery.TryComp(uid, out var body)
                || !_fixturesQuery.TryComp(uid, out var fixtures)
                || !TryGetHardFixture(fixtures, out var ourFixture, out var mask))
                continue;

            var direction = travel / distance;
            var nearest = float.MaxValue;
            foreach (var hit in _physics.IntersectRay(xform.MapID, new CollisionRay(start, direction, mask), distance, uid, false))
            {
                if (hit.Distance < nearest
                    && Transform(hit.HitEntity).GridUid == grid
                    && IsWall(uid, body, ourFixture, hit.HitEntity))
                    nearest = hit.Distance;
            }

            if (nearest == float.MaxValue)
                continue;

            var half = _lookup.GetWorldAABB(uid, xform).Size / 2f;
            var reach = MathF.Abs(direction.X) * half.X + MathF.Abs(direction.Y) * half.Y;

            // Clear of the wall, even if they were already pressed into it, or the next step starts inside it and sees no
            // face to cross. Stopped against the hull, they go along with it.
            var back = nearest - reach - Gap;
            _transform.SetWorldPosition((uid, xform), start + direction * back);
            var along = xform.GridUid == grid ? Vector2.Zero : _physics.GetMapLinearVelocity(grid);
            _physics.SetLinearVelocity(uid, along, body: body);
        }

        _players.Clear();
    }
}
