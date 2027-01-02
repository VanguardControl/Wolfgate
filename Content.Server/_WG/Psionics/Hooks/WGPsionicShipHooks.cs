using Content.Server._WG.ShipAdmin;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.PlanetCities;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Psionics.Hooks;

/// <summary>What the module needs to know about ships: which grids are vessels and whether their engines burn.</summary>
public sealed partial class WGPsionicShipHooks : EntitySystem
{
    [Dependency] private WGShipAdminSystem _ships = default!;

    /// <summary>A vessel: a shuttle grid that is not a planet, a city, a port or station, or a Lattice anchor.</summary>
    public bool IsShip(EntityUid grid)
    {
        if (!HasComp<MapGridComponent>(grid) || HasComp<MapComponent>(grid) || !HasComp<ShuttleComponent>(grid)
            || HasComp<WGPlanetCityGridComponent>(grid))
            return false;

        return !_ships.IsPort(grid) && !HasAnchor(grid);
    }

    /// <summary>The ship something stands on, if it stands on one.</summary>
    public EntityUid? ShipOf(EntityUid uid)
    {
        return Transform(uid).GridUid is { } grid && IsShip(grid) ? grid : null;
    }

    /// <summary>Whether a Lattice anchor stands on this grid.</summary>
    public bool HasAnchor(EntityUid grid)
    {
        var query = EntityQueryEnumerator<WGLatticeAnchorComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Whether the grid's thrusters are firing now. Gyroscopes turning it don't count.</summary>
    public bool EnginesBurning(EntityUid grid)
    {
        return TryComp<ShuttleComponent>(grid, out var shuttle) && shuttle.ThrustDirections != DirectionFlag.None;
    }
}
