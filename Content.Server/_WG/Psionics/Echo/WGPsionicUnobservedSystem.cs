using Content.Server._WG.Psionics.Hooks;
using Content.Shared._WG.Psionics.Undertow;
using Content.Server.Atmos.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Unobserved: while nobody has the psion in sight, they step to a spot nobody has in sight either, one they could
/// walk to without passing a wall, a door or an airtight tile.
/// </summary>
public sealed partial class WGPsionicUnobservedSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    /// <summary>How far, in tiles, an observer's eye reaches.</summary>
    public const float ObserverRange = 14f;

    private const CollisionGroup Blocking = CollisionGroup.Impassable | CollisionGroup.MidImpassable
        | CollisionGroup.HighImpassable;

    private static readonly Vector2i[] Neighbours = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    /// <summary>Whether only creatures with a player count as observers. Tests turn it off to drive the check with NPCs.</summary>
    public bool ObserversNeedPlayers = true;

    private readonly HashSet<Entity<MobStateComponent>> _near = new();
    private readonly HashSet<Vector2i> _seenTiles = new();
    private readonly Queue<(Vector2i Tile, int Steps)> _queue = new();

    /// <summary>Steps the psion to the spot if nobody watches either. One refusal for every reason, so it tells them nothing.</summary>
    public bool TryStep(EntityUid psion, EntityCoordinates spot, float range, out string? refusal)
    {
        refusal = null;
        var xform = Transform(psion);
        if (xform.GridUid is not { } grid
            || !TryComp<MapGridComponent>(grid, out var gridComp)
            || _transform.GetGrid(spot) != grid)
        {
            refusal = Loc.GetString("wg-psionics-unobserved-no-way");
            return false;
        }

        var from = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var to = _map.TileIndicesFor(grid, gridComp, spot);
        var mapFrom = _transform.GetMapCoordinates(psion, xform);
        var mapTo = _transform.ToMapCoordinates(_map.GridTileToLocal(grid, gridComp, to));
        if ((mapTo.Position - mapFrom.Position).Length() > range + 0.75f
            || to == from
            || !Reachable(grid, gridComp, from, to, (int) MathF.Ceiling(range * 2f)))
        {
            refusal = Loc.GetString("wg-psionics-unobserved-no-way");
            return false;
        }

        if (Watched(psion, mapFrom, mapTo))
        {
            refusal = Loc.GetString("wg-psionics-unobserved-watched");
            return false;
        }

        if (TryComp<PullableComponent>(psion, out var pullable) && _pulling.IsPulled(psion, pullable))
            _pulling.TryStopPull(psion, pullable);
        if (TryComp<PullerComponent>(psion, out var puller) && TryComp(puller.Pulling, out PullableComponent? pulled))
            _pulling.TryStopPull(puller.Pulling.Value, pulled);

        _transform.SetCoordinates(psion, _map.GridTileToLocal(grid, gridComp, to));
        return true;
    }

    /// <summary>Whether any observer has the psion, or the spot, in line of sight.</summary>
    public bool Watched(EntityUid psion, MapCoordinates at, MapCoordinates spot)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(at, ObserverRange + (spot.Position - at.Position).Length(), _near);
        foreach (var mob in _near)
        {
            if (!IsObserver(mob, psion))
                continue;

            var eye = _transform.GetMapCoordinates(mob);
            if (_examine.InRangeUnOccluded(eye, at, ObserverRange, null)
                || _examine.InRangeUnOccluded(eye, spot, ObserverRange, null))
                return true;
        }

        return false;
    }

    /// <summary>A living, conscious creature with a player, other than the psion, on the surface of the world.</summary>
    public bool IsObserver(EntityUid uid, EntityUid psion)
    {
        return uid != psion
            && (!ObserversNeedPlayers || HasComp<ActorComponent>(uid))
            && _bodies.IsLivingMind(uid)
            && !_bodies.IsIncapacitated(uid)
            && !HasComp<WGPsionicSunkComponent>(uid);
    }

    /// <summary>A walk over open floor from one tile to another, capped at so many steps.</summary>
    private bool Reachable(EntityUid grid, MapGridComponent gridComp, Vector2i from, Vector2i to, int steps)
    {
        if (!Open(grid, gridComp, to))
            return false;

        _seenTiles.Clear();
        _queue.Clear();
        _seenTiles.Add(from);
        _queue.Enqueue((from, 0));
        while (_queue.TryDequeue(out var cur))
        {
            if (cur.Tile == to)
                return true;

            if (cur.Steps >= steps)
                continue;

            foreach (var offset in Neighbours)
            {
                var next = cur.Tile + offset;
                if (_seenTiles.Add(next) && Open(grid, gridComp, next))
                    _queue.Enqueue((next, cur.Steps + 1));
            }
        }

        return false;
    }

    /// <summary>Floor a body can stand on: no wall, door, airtight tile or space.</summary>
    private bool Open(EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, gridComp, tile, out var tileRef) || _turf.IsSpace(tileRef))
            return false;

        var anchored = _map.GetAnchoredEntities(grid, gridComp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid) || HasComp<AirtightComponent>(uid))
                return false;
        }

        return !_turf.IsTileBlocked(grid, tile, Blocking, gridComp);
    }
}
