using Robust.Shared.Configuration;

namespace Content.Shared._WG.AugmentInsurance;

/// <summary>What insuring augments costs and pays. Replicated so the creator shows the server's numbers.</summary>
[CVarDefs]
public sealed class WGAugmentInsuranceCVars
{
    /// <summary>The share of its price an insured augment costs each round.</summary>
    public static readonly CVarDef<float> Fee =
        CVarDef.Create("wg.augment_insurance.fee", 0.05f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// The share of its price a lost augment pays back; 0 turns insurance off. It never pays more than the creator
    /// buys the augment back for, whatever this is set to.
    /// </summary>
    public static readonly CVarDef<float> Payout =
        CVarDef.Create("wg.augment_insurance.payout", 0.4f, CVar.SERVER | CVar.REPLICATED);
}
