using Content.Shared._WG.Traders;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.Psionics.Progression;

/// <summary>What a shrine is to a body, predicted on both sides: water to stand on for those looking into the Undertow, and nothing to walk into.</summary>
public sealed partial class WGPsionicShrineWaterSystem : EntitySystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicShrineComponent, InteractionRangeBonusEvent>(OnReach);
        SubscribeLocalEvent<WGPsionicAfloatComponent, IsWeightlessEvent>(OnWeightless, before: new[] { typeof(SharedJetpackSystem) });
        SubscribeLocalEvent<WGPsionicAfloatComponent, ComponentStartup>(OnStartup);
    }

    /// <summary>It has no edge to be near to, so its outline and its examine line reach as far as a hand on it does.</summary>
    private void OnReach(Entity<WGPsionicShrineComponent> ent, ref InteractionRangeBonusEvent args)
    {
        args.Bonus += WGPsionicShrineComponent.Reach - SharedInteractionSystem.InteractionRange;
    }

    private void OnStartup(Entity<WGPsionicAfloatComponent> ent, ref ComponentStartup args)
    {
        _gravity.RefreshWeightless(ent.Owner);
    }

    private void OnWeightless(Entity<WGPsionicAfloatComponent> ent, ref IsWeightlessEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.IsWeightless = false;
        args.Handled = true;
    }
}
