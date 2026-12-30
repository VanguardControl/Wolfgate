using Content.Shared._WG.Savings;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Bank;

public abstract partial class SharedBankSystem
{
    [Dependency] private IPrototypeManager _wgPrototype = default!;

    /// <summary>
    /// Splits a deposit between the bank and savings as the deposit tax does. What savings have no room for stays in the
    /// bank.
    /// </summary>
    /// <param name="savings">Everything in savings, money on hold included.</param>
    public void WGSplitDeposit(int deposit, int balance, long savings, out int toBank, out int toSavings)
    {
        GetTaxedDepositAmount(deposit, balance, out toBank, out toSavings);
        if (toSavings <= 0 || !_wgPrototype.TryIndex(WGSavingsInterestPrototype.Default, out var limits))
            return;

        toSavings = (int) Math.Min(toSavings, limits.Room(savings));
        toBank = deposit - toSavings;
    }
}
