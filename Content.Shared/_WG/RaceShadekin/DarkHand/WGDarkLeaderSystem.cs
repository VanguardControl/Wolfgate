using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceShadekin.DarkHand;

/// <summary>Keeps someone who leads by the hand at a walk.</summary>
public sealed partial class WGDarkLeaderSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDarkLeaderComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<WGDarkLeaderComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        // The speed is worked out once more as the hands part.
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running && TryComp<MovementSpeedModifierComponent>(ent, out var move)
            && move.BaseSprintSpeed > move.BaseWalkSpeed)
            args.ModifySpeed(1f, move.BaseWalkSpeed / move.BaseSprintSpeed);
    }
}
