using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Server._WG.Psionics.Fold;

public sealed partial class WGPsionicFoldSystem
{
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;

    /// <summary>How far from the psion somebody fetched is set down.</summary>
    private const float FetchGap = 0.8f;

    /// <summary>
    /// Fetch: somebody who is down is at the psion's side at once. Glass is no help to anyone dying or dead behind it, but
    /// it does keep in somebody who only lay down.
    /// </summary>
    public bool Fetch(EntityUid user, EntityUid target, float range, out string? refusal)
    {
        refusal = null;
        if (target == user || !HasComp<MobStateComponent>(target) || !_bodies.IsLying(target))
        {
            refusal = Loc.GetString("wg-psionics-fetch-standing");
            return false;
        }

        var from = _transform.GetMapCoordinates(target);
        var here = _transform.GetMapCoordinates(user);
        if (from.MapId == MapId.Nullspace || from.MapId != here.MapId || (from.Position - here.Position).Length() > range)
        {
            refusal = Loc.GetString("wg-psionics-fetch-far");
            return false;
        }

        if (_containers.IsEntityInContainer(target) || _containers.IsEntityInContainer(user) || _deep.IsInDeep(target)
            || HasComp<WGChamberOccupantComponent>(target)
            || !_bodies.IsIncapacitated(target) && !ClearWay(from, here, target))
        {
            refusal = Loc.GetString("wg-psionics-fetch-shut-in");
            return false;
        }

        if (TryComp<PullableComponent>(target, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(target, pullable);

        if (TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((target, buckle), user);

        var at = Beside(here, from.Position);
        _transform.SetCoordinates(target, _map.TryFindGridAt(at, out var grid, out _)
            ? _transform.ToCoordinates(grid, at)
            : _transform.ToCoordinates(at));
        _physics.SetLinearVelocity(target, Vector2.Zero);
        _psionics.Shimmer(Transform(target).Coordinates, ColourOf(user), 0.8f, 0.5f, WGShimmerShape.Fold);
        return true;
    }

    /// <summary>Whether a body could be carried in a straight line from one place to another.</summary>
    private bool ClearWay(MapCoordinates from, MapCoordinates to, EntityUid ignored)
    {
        var way = to.Position - from.Position;
        var length = way.Length();
        if (length < 0.3f)
            return true;

        var ray = new CollisionRay(from.Position, way / length, WallMask);
        foreach (var _ in _physics.IntersectRay(from.MapId, ray, length, ignored, true))
        {
            return false;
        }

        return true;
    }

    /// <summary>A clear place beside somebody, on the side a thing comes from if it can be. Their own place if there is none.</summary>
    private MapCoordinates Beside(MapCoordinates here, Vector2 from)
    {
        var way = from - here.Position;
        var start = way.LengthSquared() > 0.01f ? new Angle(way) : Angle.Zero;
        for (var i = 0; i < 8; i++)
        {
            // Straight ahead first, then further and further round on either side.
            var turn = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1) * MathF.PI / 4f;
            var at = new MapCoordinates(here.Position + (start + turn).ToVec() * FetchGap, here.MapId);
            if (!Blocked(at) && ClearWay(here, at, EntityUid.Invalid))
                return at;
        }

        return here;
    }
}
