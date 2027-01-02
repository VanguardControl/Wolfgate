using System.Linq;
using System.Numerics;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.NpcSquads;

/// <summary>Where a man can stand: on a clear tile, and beside a ship that has landed there, not under her.</summary>
public sealed partial class WGSquadSystem
{
    /// <summary>Clear tiles there have to be beside a ship for a squad to stand there, and how far from her they are looked for.</summary>
    private const int ShipRoom = 3, ShipSearch = 40;

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>
    /// A tile a man can stand on at or near a point of a map: its own, else the nearest clear one within two tiles. For a
    /// point further under a ship it is one beside her, on the side of <paramref name="from"/> if that is given.
    /// </summary>
    public EntityCoordinates Footing(EntityUid map, Vector2 world, Vector2? from = null)
    {
        var at = new EntityCoordinates(map, Vector2.Transform(world, _transform.GetInvWorldMatrix(map)));
        return TryComp<MapGridComponent>(map, out var grid) ? Near((map, grid), world) ?? Beside((map, grid), world, from) ?? at : at;
    }

    /// <summary>Whether a ship, or any other grid than the map itself, lies over a point of a map.</summary>
    public bool IsUnderShip(EntityUid map, Vector2 world) => _maps.TryFindGridAt(map, world, out var grid, out _) && grid != map;

    /// <summary>Whether a man can stand on the very tile at a point of a map, with no ship on it.</summary>
    public bool IsClear(EntityUid map, Vector2 world)
    {
        return TryComp<MapGridComponent>(map, out var grid) && !IsUnderShip(map, world) && IsOpen((map, grid), _maps.WorldToTile(map, grid, world));
    }

    /// <summary>A point so many tiles along the way to another. If a ship is over it, the first one past her.</summary>
    public Vector2 Along(EntityUid map, Vector2 from, Vector2 to, float tiles)
    {
        var length = (to - from).Length();
        for (; tiles < length; tiles += ShipRoom)
        {
            var at = from + (to - from) * (tiles / length);
            if (!IsUnderShip(map, at))
                return at;
        }

        return to;
    }

    private bool IsOpen(Entity<MapGridComponent> ground, Vector2i tile)
    {
        return _maps.TryGetTileRef(ground, ground, tile, out var turf) && !turf.Tile.IsEmpty
            && !_turf.IsTileBlocked(ground, tile, CollisionGroup.Impassable | CollisionGroup.MidImpassable, ground);
    }

    /// <summary>The nearest clear tile within two tiles of a point.</summary>
    private EntityCoordinates? Near(Entity<MapGridComponent> ground, Vector2 world)
    {
        var origin = _maps.WorldToTile(ground, ground, world);
        for (var ring = 0; ring <= 2; ring++)
        {
            for (var dx = -ring; dx <= ring; dx++)
            for (var dy = -ring; dy <= ring; dy++)
            {
                var tile = origin + new Vector2i(dx, dy);
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == ring && IsOpen(ground, tile) && !IsUnderShip(ground, _maps.GridTileToWorldPos(ground, ground, tile)))
                    return _maps.GridTileToLocal(ground, ground, tile);
            }
        }

        return null;
    }

    /// <summary>A clear tile beside the ship over a point, past the last of her toward <paramref name="from"/> or else toward her nearest side.</summary>
    private EntityCoordinates? Beside(Entity<MapGridComponent> ground, Vector2 world, Vector2? from)
    {
        if (!_maps.TryFindGridAt(ground, world, out var ship, out var hull) || ship == ground.Owner)
            return null;

        var across = hull.LocalAABB.Size.Length();
        var way = from is { } side ? side - world : Vector2.Zero;
        if (way.Length() > 1f)
            across = MathF.Min(across, way.Length());
        else
            way = Outward(ship, hull, world);

        way = Vector2.Normalize(way);
        var last = 0;
        for (var step = 1; step <= across; step++)
        {
            if (_maps.TryFindGridAt(ground, world + way * step, out var over, out _) && over == ship)
                last = step;
        }

        var room = 0;
        for (var step = last + 1; step <= last + ShipSearch; step++)
        {
            var at = world + way * step;
            room = IsUnderShip(ground, at) ? 0 : room + 1;
            if (room >= ShipRoom && Near(ground, at) is { } place)
                return place;
        }

        return null;
    }

    /// <summary>The way from a point aboard to the nearest side of a ship.</summary>
    private Vector2 Outward(EntityUid ship, MapGridComponent hull, Vector2 world)
    {
        var at = Vector2.Transform(world, _transform.GetInvWorldMatrix(ship));
        var box = hull.LocalAABB;
        (float Off, Vector2 Way)[] sides =
        {
            (at.X - box.Left, -Vector2.UnitX), (box.Right - at.X, Vector2.UnitX), (at.Y - box.Bottom, -Vector2.UnitY), (box.Top - at.Y, Vector2.UnitY),
        };
        return _transform.GetWorldRotation(ship).RotateVec(sides.MinBy(side => side.Off).Way);
    }

    /// <summary>What a squad's places are on: the ground its orders are for, though its first man may have stepped onto a ship there, or else what he stands on.</summary>
    private EntityUid? Ground(WGSquadComponent squad, EntityUid first)
    {
        var xform = Transform(first);
        var named = (squad.Order == WGSquadOrder.Withdraw ? squad.Rally : null) ?? squad.Objective ?? squad.Posts.FirstOrNull();
        return named is { } at && _transform.GetGrid(at) == xform.MapUid ? xform.MapUid : xform.GridUid ?? xform.MapUid;
    }

    /// <summary>A place a squad was given on the ground, or one beside the ship that has come down on it, as <see cref="Footing"/> has it.</summary>
    private EntityCoordinates Freed(EntityUid ground, EntityCoordinates place, Vector2? from = null)
    {
        return _transform.GetGrid(place) == ground && _transform.ToWorldPosition(place) is var at && IsUnderShip(ground, at) ? Footing(ground, at, from) : place;
    }
}
