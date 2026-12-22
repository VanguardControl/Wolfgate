using System.Numerics;
using Content.Server._WG.RadarMenu;
using Robust.Shared.Map.Components;

namespace Content.Server._Mono.NPC.HTN;

public sealed partial class ShipSteererComponent
{
    /// <summary>How far short of its destination a helm's autopilot stops, so it doesn't run into the ship it was sent to.</summary>
    [ViewVariables]
    public float WGStandoff;
}

public sealed partial class ShipSteeringSystem
{
    /// <summary>
    /// How far from its destination a helm's autopilot has to stay to clear the hull that destination is on. The target's
    /// hull is left out of obstacle avoidance, so without this it flew right into it and called that arriving. Grows as
    /// the ship nears a corner of the hull, and is zero for a destination in open space.
    /// </summary>
    private float WgStandoff(EntityUid pilot, Entity<MapGridComponent> ship, EntityUid? targetGrid, float distance)
    {
        // On a planet's surface the map itself is the grid under every destination.
        if (targetGrid is not { } target || target == ship.Owner || HasComp<MapComponent>(target)
            || !_gridQuery.TryComp(target, out var targetComp)
            || !WgIsHelmAutopilot(pilot) || HasComp<WGAutoOrbitComponent>(pilot))
        {
            return 0f;
        }

        var ownBox = ship.Comp.LocalAABB;
        var centre = Vector2.Transform(ownBox.Center, _transform.GetWorldMatrix(ship.Owner));
        var local = Vector2.Transform(centre, _transform.GetInvWorldMatrix(target));
        var gap = (local - targetComp.LocalAABB.ClosestPoint(local)).Length() - ownBox.Size.Length() * 0.5f;
        return MathF.Max(0f, distance - gap);
    }
}
