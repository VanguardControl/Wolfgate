using Content.Shared.EntityEffects;
using Content.Shared.Rejuvenate;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Shrines;

/// <summary>
/// Heals everything a rejuvenate heals: damage, wounds, organs, lost limbs, blood, pain. Handcuffs stay on; the
/// fountain mends the body, it doesn't free prisoners.
/// </summary>
public sealed partial class WGLifeSurge : EntityEffect
{
    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("reagent-effect-guidebook-wg-life-surge", ("chance", Probability));

    public override void Effect(EntityEffectBaseArgs args)
    {
        args.EntityManager.EventBus.RaiseLocalEvent(args.TargetEntity, new RejuvenateEvent { WGFreeCuffs = false });
    }
}
