using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Psionics.Counters;

/// <summary>Dulls a psion for a while: they keep the Holds they carry and can draw no new one.</summary>
public sealed partial class WGPsionicDull : EntityEffect
{
    /// <summary>How long each tick of the drug keeps the quiet away.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(2);

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("wg-reagent-effect-guidebook-psionic-dull", ("chance", Probability), ("time", Duration.TotalSeconds));

    public override void Effect(EntityEffectBaseArgs args)
    {
        var ev = new WGPsionicDullEvent(args.TargetEntity, Duration);
        args.EntityManager.EventBus.RaiseLocalEvent(args.TargetEntity, ref ev, true);
    }
}

/// <summary>Raised on someone, and broadcast, when a dulling drug works on them.</summary>
[ByRefEvent]
public readonly record struct WGPsionicDullEvent(EntityUid Target, TimeSpan Duration);
