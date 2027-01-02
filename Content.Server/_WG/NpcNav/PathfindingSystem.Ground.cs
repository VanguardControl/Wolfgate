using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcNav;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.NPC.Pathfinding;

/// <summary>
/// Paths over a planet's ground reckon in steps along its tiles, so they reach across open country, and go round the ships
/// standing on it. A ship is a grid of her own, and the ground's navmesh shows nothing of her.
/// </summary>
public sealed partial class PathfindingSystem
{
    /// <summary>Tiles a path over a planet's ground may look at, however many ticks it takes.</summary>
    private const int WgGroundLimit = 2048;

    /// <summary>How far round start and goal a path knows of ships, in tiles.</summary>
    private const float WgShipReach = 32f;

    /// <summary>What a step beside a ship costs somebody standing too close to her, in tiles.</summary>
    private const float WgTightCost = 3f;

    /// <summary>How long what a waiting path knows of the ships holds good.</summary>
    private static readonly TimeSpan WgWayKept = TimeSpan.FromSeconds(0.25);

    /// <summary>How long a ship's outline is kept after the last path that came near her.</summary>
    private static readonly TimeSpan WgOutlineKept = TimeSpan.FromMinutes(5);

    private readonly Dictionary<EntityUid, (WGHullOutline Outline, GameTick Made, TimeSpan UsedAt)> _wgOutlines = new();
    private readonly List<Vector2i> _wgDeck = new();
    private List<Entity<MapGridComponent>> _wgShips = new();
    private TimeSpan _wgNextOutlineSweep;

    /// <summary>
    /// Notes which ships are near the paths about to start. Called on the main thread, before the parallel loop, and not
    /// counted in the time the tick has for paths.
    /// </summary>
    private void WgNoteGround(int amount)
    {
        var now = _timing.CurTime;
        for (var i = 0; i < amount; i++)
        {
            var request = _pathRequests[i];
            if (request.Started || request.Task.IsCompleted || request.WgWay != null && now < request.WgWayUntil)
                continue;

            request.WgWay = WgGetWay(request);
            request.WgWayUntil = now + WgWayKept;
        }

        _stopwatch.Restart();
        if (now < _wgNextOutlineSweep)
            return;

        _wgNextOutlineSweep = now + WgOutlineKept;
        foreach (var ship in _wgOutlines.Where(ship => now - ship.Value.UsedAt > WgOutlineKept).Select(ship => ship.Key).ToList())
        {
            _wgOutlines.Remove(ship);
        }
    }

    /// <summary>What a path has to know of the planet's ground it runs over; null for one that runs, or ends, anywhere else.</summary>
    private WGGroundWay? WgGetWay(PathRequest request)
    {
        if (_transform.GetGrid(request.Start) is not { } ground || !_xformQuery.TryComp(ground, out var xform) || xform.MapUid != ground)
            return null;

        var from = _transform.ToMapCoordinates(request.Start).Position;
        var to = from;
        if (request is AStarPathRequest astar)
        {
            if (_transform.GetGrid(astar.End) != ground)
                return null;

            to = _transform.ToMapCoordinates(astar.End).Position;
        }

        var ships = new List<WGHullOutline>();
        _wgShips.Clear();
        _maps.FindGridsIntersecting(xform.MapID, new Box2(Vector2.Min(from, to), Vector2.Max(from, to)).Enlarged(WgShipReach),
            ref _wgShips, approx: true, includeMap: false);
        foreach (var ship in _wgShips)
        {
            ships.Add(WgGetOutline(ship));
        }

        return new WGGroundWay(ground, from, to, ships);
    }

    /// <summary>A ship's outline on the ground, made anew once she has moved or changed, once a tick at most.</summary>
    private WGHullOutline WgGetOutline(Entity<MapGridComponent> ship)
    {
        var (_, _, toGround, toShip) = _transform.GetWorldPositionRotationMatrixWithInv(ship.Owner);
        var made = _timing.CurTick;
        if (_wgOutlines.TryGetValue(ship, out var known)
            && (known.Made == made || known.Outline.ToShip == toShip && known.Made > ship.Comp.LastTileModifiedTick))
        {
            _wgOutlines[ship] = known with { UsedAt = _timing.CurTime };
            return known.Outline;
        }

        _wgDeck.Clear();
        foreach (var tile in _maps.GetAllTiles(ship, ship))
        {
            _wgDeck.Add(tile.GridIndices);
        }

        var outline = new WGHullOutline(_wgDeck, toGround, toShip);
        _wgOutlines[ship] = (outline, made, _timing.CurTime);
        return outline;
    }

    /// <summary>What a search reckons is left of the way from one tile to its goal.</summary>
    private float WgGuess(PathRequest request, PathPoly goal, PathPoly node)
    {
        return request.WgWay is { } way && node.GraphUid == way.Ground
            ? way.Guess(node.Box.Center)
            : OctileDistance(goal, node) * (1.0f + 1.0f / 1000.0f);
    }

    /// <summary>Whether a search may look at one more tile. Over a planet's ground every tick it takes counts together.</summary>
    private static bool WgMayLook(PathRequest request, int count)
    {
        return request.WgWay is { } way ? way.Looked++ < WgGroundLimit : count < NodeLimit;
    }

    /// <summary>Whether a ship standing on the ground keeps a path from going from one tile to the next.</summary>
    private static bool WgShipBars(PathRequest request, PathPoly from, PathPoly to, ref float modifier)
    {
        if (request.WgWay is not { } way || to.GraphUid != way.Ground)
            return false;

        var bars = way.Bars(from.Box.Center.Floored(), to.Box.Center.Floored(), out var tight);
        if (tight)
            modifier += WgTightCost;
        return bars;
    }
}
