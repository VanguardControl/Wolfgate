using Content.Server._Mono.Drone.Components;
using Content.Server._Mono.GridClaimer;
using Content.Server._NF.Worldgen.Components.Debris;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Shared._NF.Shipyard.Components;
using Robust.Server.Physics;

namespace Content.Server._WG.Planets;

/// <summary>
/// Tells asteroids and worldgen wrecks, and the pieces they break into, from ships. Planets leave debris alone: the
/// gravity well doesn't pull it and orbit doesn't decay it, so rocks never pile into planet transit. They leave drones
/// and encounters' ships alone as well, or one shot down over a world would come down on whatever stands there.
/// </summary>
public sealed class WGLooseDebrisSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PostGridSplitEvent>(OnPostSplit);
    }

    private void OnPostSplit(ref PostGridSplitEvent args)
    {
        if (IsDebris(args.OldGrid))
            EnsureComp<WGLooseDebrisComponent>(args.Grid);
        else if (StaysUp(args.OldGrid))
            EnsureComp<WGWildWreckComponent>(args.Grid);
    }

    /// <summary>Whether a grid is unclaimed debris. A claimed or deeded one is somebody's ship.</summary>
    public bool IsDebris(EntityUid grid)
    {
        // SpaceDebris stays put; OwnedDebris comes off when a rock drifts out of its world chunk's map.
        return (HasComp<SpaceDebrisComponent>(grid) || HasComp<OwnedDebrisComponent>(grid) || HasComp<WGLooseDebrisComponent>(grid))
               && !IsClaimed(grid);
    }

    /// <summary>Whether planets leave a grid alone: debris, or a drone or an encounter's ship, or a piece of one, that no player has taken.</summary>
    public bool StaysUp(EntityUid grid)
    {
        return IsDebris(grid)
               || (HasComp<HostileDroneGridComponent>(grid) || HasComp<WGEncounterGridComponent>(grid) || HasComp<WGWildWreckComponent>(grid))
               && !HasComp<WGCrewSeizedHullComponent>(grid)
               && !IsClaimed(grid);
    }

    private bool IsClaimed(EntityUid grid)
    {
        return HasComp<ShuttleDeedComponent>(grid) || TryComp<ClaimableGridComponent>(grid, out var claimable) && claimable.Claimed;
    }
}
