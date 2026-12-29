using Content.Client._NF.Bank.UI;
using Content.Client._WG.BioAugments; // WOLFGATE(BioAugments)
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.Savings; // WOLFGATE(Savings)

namespace Content.Client.Cargo.BUI;

public sealed class BankATMMenuBoundUserInterface : BoundUserInterface
{
    private BankATMMenu? _menu;

    public BankATMMenuBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) {}

    protected override void Open()
    {
        base.Open();

        _menu = new BankATMMenu();
        WGChemicalWithdrawal.Attach(_menu, _menu.ChemicalReserves, SendMessage); // WOLFGATE(BioAugments): withdraw stored chemicals
        _menu.WithdrawRequest += OnWithdraw;
        _menu.DepositRequest += OnDeposit;
        _menu.SavingsTransferRequest += (amount, toSavings) => SendMessage(new WGSavingsTransferMessage(amount, toSavings)); // WOLFGATE(Savings): bank and savings transfers
        _menu.OnClose += Close;
        _menu.OpenCentered();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _menu?.Dispose();
        }
    }

    private void OnWithdraw()
    {
        if (_menu?.Amount is not int amount)
            return;

        SendMessage(new BankWithdrawMessage(amount));
    }

    private void OnDeposit()
    {
        SendMessage(new BankDepositMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not BankATMMenuInterfaceState bankState)
            return;

        _menu?.SetEnabled(bankState.Enabled);
        _menu?.SetSavingsHeld(bankState.WGSavingsHeld); // WOLFGATE(Savings)
        _menu?.SetBalance(bankState.Balance, bankState.Savings);
        _menu?.SetDeposit(bankState.Deposit);
    }

    // WOLFGATE(Savings) START: a refused transfer is explained in the window, which would cover a popup
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is WGSavingsResultMessage result)
            _menu?.SetSavingsRefusal(result.Refusal);
    }
    // WOLFGATE END
}
