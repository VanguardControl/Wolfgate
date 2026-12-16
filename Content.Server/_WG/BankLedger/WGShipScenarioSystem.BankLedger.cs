using Content.Server._WG.BankLedger;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

public sealed partial class WGShipScenarioSystem
{
    /// <summary>Labels crew ship payments and refunds in the bank ledger (#1347).</summary>
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;

    /// <summary>Pays a crew ship contribution back, as a crew payment in the bank ledger.</summary>
    private bool RefundDeposit(ICommonSession session, PlayerPreferences preferences, HumanoidCharacterProfile profile, int amount)
    {
        using var reason = _bankLedger.Reason(WGBankLedgerKind.CrewPayment);
        return _bank.TryBankDeposit(session, preferences, profile, amount, out _);
    }
}
