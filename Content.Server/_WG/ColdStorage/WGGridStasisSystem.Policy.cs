using Content.Server._WG.AsteroidMining;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ColdStorage;

/// <summary>Which grids may enter stasis.</summary>
public sealed partial class WGGridStasisSystem
{
    [Dependency] private WGDormancySystem _dormancy = default!;

    /// <summary>Grids holding up the Lattice, which reads every anchor and relay in the sector wherever players are.</summary>
    private readonly HashSet<EntityUid> _anchored = new();

    /// <summary>Starts watching new grids and refreshes what decides each one's policy, which rarely changes.</summary>
    private void RefreshRegistry()
    {
        _anchored.Clear();
        var anchors = AllEntityQuery<WGLatticeAnchorComponent, TransformComponent>();
        while (anchors.MoveNext(out _, out _, out var anchorXform))
        {
            if (anchorXform.GridUid is { } held)
                _anchored.Add(held);
        }

        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!_grids.TryGetValue(uid, out var rec))
                _grids[uid] = rec = new WGStasisGrid { Grid = uid };

            rec.Policy = PolicyOf(uid, xform);
        }
    }

    /// <summary>What may happen to a grid by where it is and who owns it.</summary>
    public WGStasisPolicy PolicyOf(EntityUid grid, TransformComponent xform)
    {
        // Planets and anything standing on one are Dormancy's; a jump, a vehicle's cabin and a rock are never worth it,
        // and an anchor asleep would count as lost.
        if (xform.MapUid is not { } map
            || map == grid
            || xform.ParentUid != map
            || _dormancy.PlanetOf(map) != null
            || HasComp<FTLMapComponent>(map)
            || HasComp<VehicleInteriorLinkComponent>(map)
            || HasComp<VehicleInteriorComponent>(grid)
            || HasComp<WGAsteroidGridComponent>(grid)
            || HasComp<WGLatticeAnchorStationComponent>(grid)
            || _anchored.Contains(grid))
            return WGStasisPolicy.Never;

        // A hull claimed from its crew is its owner's, whatever it still carries from them.
        if (IsOwned(grid))
            return WGStasisPolicy.PlayerShip;

        if (HasComp<WGEncounterGridComponent>(grid) || HasComp<WGCrewShipProfileComponent>(grid))
            return WGStasisPolicy.NpcShip;

        return IsStation(grid) ? WGStasisPolicy.Station : WGStasisPolicy.Ownerless;
    }

    /// <summary>Whether a ship has a deed out for it, or a player's account registered as its owner.</summary>
    private bool IsOwned(EntityUid grid)
    {
        return HasComp<ShuttleDeedComponent>(grid) || TryComp<WGShipAccessComponent>(grid, out var access) && access.OwnerUsers.Count > 0;
    }

    /// <summary>A station's grid or a point of interest's; a bought ship may be its own station for late joins, but its owner makes it a ship.</summary>
    private bool IsStation(EntityUid grid)
    {
        return (HasComp<StationMemberComponent>(grid) || HasComp<WGTradeStationComponent>(grid)) && !IsOwned(grid);
    }
}
