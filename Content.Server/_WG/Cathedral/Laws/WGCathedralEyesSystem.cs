using System.Numerics;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Bed.Sleep;
using Content.Shared.Examine;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>What is on a visitor's screen, and whether they look at it. What nobody looks at on the Shard isn't settled.</summary>
public sealed partial class WGCathedralEyesSystem : EntitySystem
{
    /// <summary>Tiles to either side of a player, and up and down, on the widest screen their settings allow.</summary>
    public const int Across = 15, Down = 8;

    /// <summary>The least there may be from a player to something that comes or goes without their seeing it.</summary>
    public const float Unseen = 14f;

    /// <summary>The cosine of how far to either side of the way they face somebody still looks at a thing.</summary>
    private const float Quarter = 0.707f;

    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    /// <summary>Whether something this far off a player is on their screen, or would be if theirs were the widest there is.</summary>
    public bool IsOnScreen(EntityUid mob, Vector2 off)
    {
        const float wide = Across + 1f, high = Down + 1f;
        // Past its corners it doesn't matter how they have turned it.
        if (off.LengthSquared() > wide * wide + high * high)
            return false;

        // Each of those in a vehicle may have turned it another way.
        if (HasComp<VehicleInteriorComponent>(mob))
            return true;

        var seen = Turned(mob, off);
        return MathF.Abs(seen.X) <= wide && MathF.Abs(seen.Y) <= high;
    }

    /// <summary>Whether something this far off a player could come or go without their seeing it.</summary>
    public bool IsUnseen(EntityUid mob, Vector2 off)
    {
        return off.LengthSquared() >= Unseen * Unseen && !IsOnScreen(mob, off);
    }

    /// <summary>Whether a visitor who isn't Choir can see a thing: on screen, in front of them, eyes open, nothing between.</summary>
    public bool On(EntityUid thing, int most = Across)
    {
        var xform = Transform(thing);
        if (!HasComp<WGCathedralLayerComponent>(xform.MapUid))
            return false;

        var at = _transform.GetWorldPosition(xform);
        foreach (var (_, mob, outside) in _world.Present())
        {
            if (Transform(outside).MapUid == xform.MapUid && Looks(outside, at, most) && CanLook(mob)
                && _examine.InRangeUnOccluded(outside, thing, most * 1.5f))
                return true;
        }

        return false;
    }

    /// <summary>Whether somebody has eyes that count: a visitor's, open, and not lying on the floor.</summary>
    public bool CanLook(EntityUid mob)
    {
        return !HasComp<GhostComponent>(mob) && _mobs.IsAlive(mob) && !_standing.IsDown(mob) && !HasComp<SleepingComponent>(mob)
               && !_sight.IsShut(mob) && CompOrNull<BlindableComponent>(mob)?.IsBlind != true && !_world.Belongs(mob);
    }

    private bool Looks(EntityUid mob, Vector2 at, int most)
    {
        var off = at - _transform.GetWorldPosition(mob);
        // Out of a vehicle they look to every side.
        if (HasComp<VehicleInteriorComponent>(mob))
            return Math.Max(MathF.Abs(off.X), MathF.Abs(off.Y)) <= Math.Min(most, Across) + 0.5f;

        var seen = Turned(mob, off);
        if (MathF.Abs(seen.X) > Math.Min(most, Across) + 0.5f || MathF.Abs(seen.Y) > Math.Min(most, Down) + 0.5f)
            return false;

        var distance = off.Length();
        return distance < 0.8f || Vector2.Dot(off / distance, _transform.GetWorldRotation(mob).ToWorldVec()) >= Quarter;
    }

    /// <summary>A way in the world as it lies on somebody's screen, which they can turn.</summary>
    private Vector2 Turned(EntityUid mob, Vector2 off)
    {
        return TryComp<InputMoverComponent>(mob, out var mover) ? (-_mover.GetParentGridAngle(mover)).RotateVec(off) : off;
    }
}
