using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AugmentInsurance;

/// <summary>What a save that takes insured copies off a character owes it for them.</summary>
public sealed record WGAugmentClaim(WGAugmentCover Cover, int Payout, Dictionary<ProtoId<WGAugmentPrototype>, int> Copies)
{
    /// <summary>The profile with the payout in its bank.</summary>
    public HumanoidCharacterProfile AddTo(HumanoidCharacterProfile profile)
    {
        return profile.WithBankBalance((int) Math.Min((long) profile.BankBalance + Payout, int.MaxValue));
    }
}

/// <summary>
/// The copies of its augments a character has insured this round. A copy leaves it with the claim it pays, so each pays
/// once. It isn't stored: an augment is only lost in the same save that pays for it, so a crash undoes both.
/// </summary>
public sealed class WGAugmentCover
{
    private readonly Dictionary<ProtoId<WGAugmentPrototype>, (int Copies, int Payout)> _insured = new();

    /// <summary>How many copies of an augment are insured.</summary>
    public int Copies(ProtoId<WGAugmentPrototype> id) => _insured.GetValueOrDefault(id).Copies;

    /// <summary>What a lost copy of an augment pays; 0 if none is insured.</summary>
    public int Payout(ProtoId<WGAugmentPrototype> id)
    {
        var (copies, payout) = _insured.GetValueOrDefault(id);
        return copies > 0 ? payout : 0;
    }

    /// <summary>Insures one more copy. Copies of the same augment pay the same.</summary>
    public void Add(ProtoId<WGAugmentPrototype> id, int payout)
    {
        var (copies, agreed) = _insured.GetValueOrDefault(id);
        _insured[id] = (copies + 1, copies > 0 ? agreed : payout);
    }

    /// <summary>Ends the cover of one copy without paying.</summary>
    public void Drop(ProtoId<WGAugmentPrototype> id)
    {
        var (copies, payout) = _insured.GetValueOrDefault(id);
        if (copies > 0)
            _insured[id] = (copies - 1, payout);
    }

    /// <summary>Ends the cover of the paid-for copies that are on the first profile and not on the second.</summary>
    /// <returns>What they pay, or null if none of them was insured.</returns>
    public WGAugmentClaim? Claim(HumanoidCharacterProfile before, HumanoidCharacterProfile after)
    {
        var left = Paid(after);
        var lost = new Dictionary<ProtoId<WGAugmentPrototype>, int>();
        var total = 0;
        foreach (var (id, owned) in Paid(before))
        {
            var (copies, payout) = _insured.GetValueOrDefault(id);
            var gone = Math.Min(owned - left.GetValueOrDefault(id), copies);
            if (gone <= 0)
                continue;

            _insured[id] = (copies - gone, payout);
            lost[id] = gone;
            total += gone * payout;
        }

        return lost.Count == 0 ? null : new WGAugmentClaim(this, total, lost);
    }

    /// <summary>Insures a claim's copies again, as the save that took them failed.</summary>
    public void Restore(WGAugmentClaim claim)
    {
        foreach (var (id, gone) in claim.Copies)
        {
            var (copies, payout) = _insured.GetValueOrDefault(id);
            _insured[id] = (copies + gone, payout);
        }
    }

    private static Dictionary<ProtoId<WGAugmentPrototype>, int> Paid(HumanoidCharacterProfile profile)
    {
        return WGAugmentRules.Copies(WGAugmentRules.Less(profile.AugmentUnlocks, profile.AugmentFound));
    }
}
