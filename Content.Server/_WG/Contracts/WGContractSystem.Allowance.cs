using Content.Server._WG.RoundAllowance;

namespace Content.Server._WG.Contracts;

/// <summary>Contract and story pay counts toward the round allowance. Deposits and refunds are the holder's own money and don't.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGAllowanceSystem _allowance = default!;

    /// <summary>Pays income from a story, less what the round allowance takes off. Returns whether it landed, and how much it is.</summary>
    private (bool Paid, int Amount) PayEarned(WGContractHolder holder, int amount, string title)
    {
        var earned = _allowance.Charge(WGAllowanceSource.Contract, holder.User, amount).Paid;
        return (Pay(holder, earned, title), earned);
    }
}
