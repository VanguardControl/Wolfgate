using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Movement.Components;

namespace Content.Shared._WG.Synthetics;

/// <summary>
/// The surge pump's speed. It is worked out after every other modifier and takes the place of any other boost
/// (overclock, a Sandevistan, drugs, gear, cybernetic legs), so none of them stack with it. Slowdowns still count.
/// </summary>
public sealed class WGServoSurgeSpeedSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGServoSurgeComponent, WolfmedSpeedFloorEvent>(OnSpeed);
    }

    private void OnSpeed(Entity<WGServoSurgeComponent> ent, ref WolfmedSpeedFloorEvent args)
    {
        if (ent.Comp.EndsAt == null || HasComp<WolfmedDownedComponent>(ent))
            return;

        args.Walk = Surge(args.Walk, args.BaseWalk, MovementSpeedModifierComponent.DefaultBaseWalkSpeed, ent.Comp.Speed);
        args.Sprint = Surge(args.Sprint, args.BaseSprint, MovementSpeedModifierComponent.DefaultBaseSprintSpeed, ent.Comp.Speed);
    }

    /// <summary>The modifier with a surge on: the surge's speed or the body's own boosted one, whichever is faster.</summary>
    public static float Surge(float modifier, float baseSpeed, float ordinaryBase, float surge)
    {
        if (baseSpeed <= 0f)
            return modifier;

        var speed = MathF.Min(modifier, 1f) * MathF.Min(baseSpeed, ordinaryBase) * surge;
        return MathF.Max(modifier, speed / baseSpeed);
    }
}
