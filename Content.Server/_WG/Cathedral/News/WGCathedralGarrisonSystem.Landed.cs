using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Planets.Hop;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Ghost;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Cathedral.News;

/// <summary>A ship that sets down within hearing of a road.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>What it counts for, and tiles from the road within which it does. The middle of every landing field is further off.</summary>
    private const float Landing = 10f, ByRoad = 30f;

    private void OnLanded(ref WGPlanetHopCompletedEvent args)
    {
        var hull = args.Hull;
        if (!TryGet(out var ground, out _) || args.MapUid != ground.Owner || !TryComp<WGCathedralLayerComponent>(ground, out var layer)
            || CompOrNull<WGCathedralLandComponent>(ground)?.Plan is not { } plan
            || !_world.Present().Any(visitor => Transform(visitor.Outside).GridUid == hull && !HasComp<GhostComponent>(visitor.Mob) && !_world.Belongs(visitor.Mob)))
            return;

        var at = Vector2.Transform(Comp<MapGridComponent>(hull).LocalAABB.Center, _transform.GetWorldMatrix(hull)) - layer.Centre;
        if (plan.Roads.Any(road => road.Line.Any(point => (point - at).LengthSquared() < ByRoad * ByRoad)))
            Noise(at + layer.Centre, Landing);
    }
}
