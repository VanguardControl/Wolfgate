using System.Numerics;
using Content.Server._WG.Augments;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Dynamics;
using PhysTransform = Robust.Shared.Physics.Transform;

namespace Content.Server._Mono.Cleanup;

/// <summary>What counts as stuck in a wall, and what space cleanup never takes.</summary>
public sealed partial class SpaceCleanupSystem
{
    /// <summary>How far inside a wall an entity's centre must sit to be stuck; one resting against a wall is reachable.</summary>
    public const float WGStuckDepth = 0.15f;

    private static readonly Vector2[] WGStuckProbes =
    {
        new(WGStuckDepth, 0f),
        new(-WGStuckDepth, 0f),
        new(0f, WGStuckDepth),
        new(0f, -WGStuckDepth),
    };

    private static readonly PhysShapeCircle WGProbe = new(0.001f);

    /// <summary>Cyberware and parts carrying paid-for augments, which price at next to nothing but aren't junk.</summary>
    private bool WGKept(EntityUid uid)
    {
        return HasComp<CyberneticsComponent>(uid) || HasComp<WGAugmentPaidComponent>(uid);
    }

    /// <summary>
    /// Whether a static fixture holds an entity fast: a wall or window, not a door, machine or table, with the
    /// entity's centre at least <see cref="WGStuckDepth"/> inside it.
    /// </summary>
    internal bool WGStuckIn(EntityUid anchored, Fixture fixture, PhysTransform xf, Vector2 localPos)
    {
        if (HasComp<DoorComponent>(anchored))
            return false;

        var layer = (CollisionGroup) fixture.CollisionLayer;
        if ((layer & CollisionGroup.Impassable) == 0
            && (layer & CollisionGroup.DiagonalWallLayer) != CollisionGroup.DiagonalWallLayer)
            return false;

        foreach (var offset in WGStuckProbes)
        {
            if (!WGOverlaps(fixture.Shape, xf, new PhysTransform(localPos + offset, 0f)))
                return false;
        }

        return true;
    }

    /// <summary>Whether a point probe overlaps a shape, through the compiled test or the reflection fallback.</summary>
    private bool WGOverlaps(IPhysShape shape, PhysTransform xf, PhysTransform xfProbe)
    {
        if (_wgTestOverlap != null)
            return _wgTestOverlap(shape, WGProbe, xf, xfProbe);

        if (_testOverlap == null)
            return false;

        _testOverlapArgs[0] = shape;
        _testOverlapArgs[1] = 0;
        _testOverlapArgs[2] = WGProbe;
        _testOverlapArgs[3] = 0;
        _testOverlapArgs[4] = xf;
        _testOverlapArgs[5] = xfProbe;
        return (bool?) _testOverlap.Invoke(_manifold, _testOverlapArgs) ?? false;
    }
}
