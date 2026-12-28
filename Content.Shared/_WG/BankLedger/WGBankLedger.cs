using Content.Shared._WG.Companies;
using Content.Shared._WG.RoundAllowance;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BankLedger;

/// <summary>What a bank ledger row was for (#1347). Stored as its number, so only add to the end.</summary>
[Serializable, NetSerializable]
public enum WGBankLedgerKind : byte
{
    Deposit,
    Withdrawal,
    ShipPurchase,
    ShipSale,
    CrewPayment,
    Loadout,
    Cyberware,
    Savings,
    Payroll,
    Salary,
    Company,
    Cash,
    Purchase,
    Sale,
    Refund,
    Contract,
    Reward,
    Fine,
    Payment,
    Admin,

    /// <summary>A chop shop's pay for a hull, printed as cash. The row moves nothing in the bank; its note has the sum.</summary>
    ChopShop,

    /// <summary>The cash from a Monolith Scion sold at a cargo pallet, noted as <see cref="ChopShop"/> is.</summary>
    Scion,
}

/// <summary>One movement of credits in or out of a character's bank account.</summary>
[Serializable, NetSerializable]
public sealed record WGBankLedgerRow(DateTime Time, WGBankLedgerKind Kind, long Amount, long BalanceAfter, string Note);

/// <summary>Asks for the played character's bank ledger and, if they are in a company, its ledger.</summary>
[Serializable, NetSerializable]
public sealed class WGBankLedgerRequestEvent : EntityEventArgs;

/// <summary>
/// The character's newest bank ledger rows, and their company's ledger as the company window would show it to them;
/// null when they are in no company. With them comes what is left of their round allowance, if there is one.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGBankLedgerEvent(List<WGBankLedgerRow> personal, List<WGCompanyLedgerEntry>? company,
    WGAllowanceView? allowance = null) : EntityEventArgs
{
    public readonly List<WGBankLedgerRow> Personal = personal;
    public readonly List<WGCompanyLedgerEntry>? Company = company;
    public readonly WGAllowanceView? Allowance = allowance;
}
