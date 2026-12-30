using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    /// <summary>
    /// Sends an ATM window the player's bank balance, savings and the cash in the slot.
    /// </summary>
    public void UpdateAtmUi(EntityUid atm, BankATMComponent component, EntityUid player, Enum uiKey)
    {
        GetInsertedCashAmount(component, out var deposit);
        var state = new BankATMMenuInterfaceState(0, 0, false, deposit);

        if (TryComp<BankAccountComponent>(player, out var bank))
        {
            state.Balance = bank.Balance;
            state.Savings = GetEntSavings(player);
            state.WGSavingsHeld = WGHeldSavings(player);
            state.Enabled = true;
        }

        _uiSystem.SetUiState(atm, uiKey, state);
    }

    /// <summary>Savings a Blackwire token has on hold, which the player can't use but which still take up room.</summary>
    private long WGHeldSavings(EntityUid player)
    {
        return _playerManager.TryGetSessionByEntity(player, out var session) ? _coins.SavingsHold(session.UserId) : 0;
    }
}
