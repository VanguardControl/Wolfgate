using System.Numerics;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Gets mobs off a ship standing on a planet's ground. She isn't docked to it, so there is no port to go by: whoever is on
/// the outside of her steps down at the nearest place.
/// </summary>
public sealed partial class MobNavigationSystem
{
    /// <summary>How many ways a mob looks for a place to step down, and how far, in tiles.</summary>
    private const int DownWays = 24, DownReach = 10;

    /// <summary>How long what a mob has found holds good while it stays on its tile.</summary>
    private static readonly TimeSpan DownKept = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobHazardSystem _hazards = default!;

    private readonly Dictionary<EntityUid, (EntityUid Ship, Vector2i Tile, EntityCoordinates? Down)> _downs = new();
    private readonly List<(Vector2 Place, Vector2 Way)> _off = new();
    private TimeSpan _downsUntil;

    /// <summary>Whether a mob on a ship can get down to the ground she stands on.</summary>
    public bool CanStepDown(EntityUid mob, EntityUid ship, EntityUid ground)
    {
        return StandsOn(ship, ground) && StepDown(mob, ship, ground) != null;
    }

    /// <summary>Whether a mob is aboard a ship standing on the ground it is to go to, and can't get down from her.</summary>
    public bool IsShutIn(EntityUid mob, EntityCoordinates destination)
    {
        return Transform(mob).GridUid is { } ship && _transform.GetGrid(destination) is { } ground && StandsOn(ship, ground)
            && StepDown(mob, ship, ground) == null;
    }

    /// <summary>Whether a grid is a ship standing on another, a planet's ground.</summary>
    private bool StandsOn(EntityUid ship, EntityUid ground)
    {
        return ship != ground && Transform(ship).MapUid == ground && HasComp<MapGridComponent>(ground);
    }

    /// <summary>The nearest place on the ground a tile clear of a ship that a mob on her can safely walk straight to.</summary>
    private EntityCoordinates? StepDown(EntityUid mob, EntityUid ship, EntityUid ground)
    {
        var map = Comp<MapGridComponent>(ship);
        var from = Vector2.Transform(_transform.GetWorldPosition(mob), _transform.GetInvWorldMatrix(ship));
        var tile = Cell(from, map.TileSize);
        if (_timing.CurTime >= _downsUntil)
        {
            _downs.Clear();
            _downsUntil = _timing.CurTime + DownKept;
        }

        if (_downs.TryGetValue(mob, out var known) && known.Ship == ship && known.Tile == tile)
            return known.Down;

        _off.Clear();
        for (var turn = 0; turn < DownWays; turn++)
        {
            var way = new Angle(turn * Math.Tau / DownWays).ToVec() * map.TileSize;
            var step = 1;
            while (step <= DownReach && !IsOff(Cell(from + way * step, map.TileSize)))
                step++;
            if (step <= DownReach)
                _off.Add((from + way * step, way));
        }

        EntityCoordinates? down = null;
        _off.Sort((a, b) => (a.Place - from).LengthSquared().CompareTo((b.Place - from).LengthSquared()));
        foreach (var (place, way) in _off)
        {
            // The last step before it is off her too.
            if (!IsSafe(place, out var to) || !IsSafe(place - way, out _))
                continue;

            if (!_interaction.InRangeUnobstructed(mob, to, DownReach + 1f, (CollisionGroup) PathfindingSystem.PathfindingCollisionMask))
                continue;

            down = to;
            break;
        }

        _downs[mob] = (ship, tile, down);
        return down;

        bool IsSafe(Vector2 at, out EntityCoordinates place)
        {
            var world = Vector2.Transform(at, _transform.GetWorldMatrix(ship));
            place = _transform.ToCoordinates(ground, new MapCoordinates(world, Transform(ground).MapID));
            if (Filled(ship, map, Cell(at, map.TileSize)))
                return true;

            return _maps.TryFindGridAt(ground, world, out var there, out var floor) && there == ground
                && Filled(ground, floor, _maps.WorldToTile(ground, floor, world)) && !_hazards.IsHazard(mob, place);
        }

        bool IsOff(Vector2i at)
        {
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                if (Filled(ship, map, at + new Vector2i(x, y)))
                    return false;
            }

            return true;
        }
    }
}
