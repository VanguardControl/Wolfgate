using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.AugmentInsurance;

/// <summary>What insuring an augment costs and pays, and how the choice is stored.</summary>
public static class WGAugmentInsuranceRules
{
    /// <summary>The entry in the stored augments of a character that insures them.</summary>
    private const string StoredEntry = "Insured:1";

    /// <summary>What one copy of an augment costs to insure for a round.</summary>
    public static int Fee(WGAugmentPrototype augment, float share) => Share(augment, share);

    /// <summary>What one lost copy pays: at most what the creator buys it back for, so losing one never beats selling it.</summary>
    public static int Payout(WGAugmentPrototype augment, float share)
    {
        return Math.Min(Share(augment, share), WGAugmentRules.Refund(augment));
    }

    private static int Share(WGAugmentPrototype augment, float share)
    {
        return (int) Math.Round(augment.Price * (double) Math.Clamp(share, 0f, 1f));
    }

    /// <summary>What insuring every augment a profile picks costs, and what losing all of them pays.</summary>
    public static (int Fee, int Payout) Quote(HumanoidCharacterProfile profile, IPrototypeManager proto, float fee, float payout)
    {
        var quote = (Fee: 0, Payout: 0);
        foreach (var pick in WGAugmentRules.Picked(profile))
        {
            if (!proto.TryIndex(pick.Augment, out var augment) || augment.Price <= 0)
                continue;

            quote.Fee += Fee(augment, fee);
            quote.Payout += Payout(augment, payout);
        }

        return quote;
    }

    /// <summary>Whether a character's stored augments are insured.</summary>
    public static bool FromStored(string? augments)
    {
        return augments != null && augments.Split(';').Any(entry => entry == StoredEntry);
    }

    /// <summary>A character's stored augments with the choice to insure them added.</summary>
    public static string AddStored(string augments, bool insured)
    {
        if (!insured)
            return augments;

        return augments.Length == 0 ? StoredEntry : augments + ";" + StoredEntry;
    }
}
