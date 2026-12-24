using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs.Components;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>
/// Who can be put somewhere else, for every move of an Oni's that does. Both sides ask it, so a client guesses only what
/// the server will do.
/// </summary>
public sealed partial class WGMoveRulesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;

    /// <summary>
    /// Whether this body can be moved by that one now. Prisoners, patients, sleepers and whoever is in someone else's arms
    /// or grip are left where they are. So is anyone who was moved just now, unless the same one has them by the arm and
    /// <paramref name="thrown"/> is set.
    /// </summary>
    public bool CanMove(EntityUid by, EntityUid target, bool thrown = false)
    {
        if (by == target || HasComp<PacifiedComponent>(by) || IsSpared(target) && !(thrown && IsCaughtBy(target, by)) || IsHelpless(target))
            return false;

        if (TryComp<PullableComponent>(target, out var pullable) && pullable.Puller is { } puller && puller != by)
            return false;

        var heaviest = CompOrNull<WGOpenHandsComponent>(by)?.MaxMass ?? 1f;
        return !Transform(target).Anchored && !(TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
               && !_gravity.IsWeightless(target) && !_gravity.IsWeightless(by)
               && TryComp<PhysicsComponent>(by, out var own) && TryComp<PhysicsComponent>(target, out var body)
               && body.BodyType is BodyType.Dynamic or BodyType.KinematicController && body.Mass <= own.Mass * heaviest;
    }

    /// <summary>Whether someone was moved a moment ago, by anyone, and is left alone for now.</summary>
    public bool IsSpared(EntityUid uid)
    {
        return TryComp<WGMovedAsideComponent>(uid, out var moved) && _timing.CurTime < moved.Until;
    }

    private bool IsCaughtBy(EntityUid uid, EntityUid by)
    {
        return CompOrNull<WGMovedAsideComponent>(uid)?.CaughtBy == by;
    }

    /// <summary>Whether someone is cuffed, asleep, too hurt to stand or act, or being carried.</summary>
    private bool IsHelpless(EntityUid uid)
    {
        return !_mobState.IsAlive(uid) || HasComp<WolfmedDownedComponent>(uid) || HasComp<SleepingComponent>(uid)
               || TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract
               || HasComp<WGShoulderRideComponent>(uid) || _containers.IsEntityInContainer(uid)
               || HasComp<MobStateComponent>(Transform(uid).ParentUid);
    }
}
