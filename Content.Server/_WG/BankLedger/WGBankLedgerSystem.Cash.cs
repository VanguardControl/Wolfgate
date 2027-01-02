using System.Globalization;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// Cash the game prints for one big sale. It is counted where it is printed, since bills are merged, split and handed on
/// before anyone banks them.
/// </summary>
public sealed partial class WGBankLedgerSystem
{
    /// <summary>The character slot a connected player plays now, or null.</summary>
    public int? PlayedSlot(NetUserId user)
    {
        return _players.TryGetSessionById(user, out var session) ? _companies.PlayedSlot(session) : null;
    }

    /// <summary>
    /// Counts printed cash in the round's totals by source and notes it in the seller's ledger. The row's amount is zero
    /// and its note holds the sum, so balances, rollbacks and totals of bank money are as they were: the cash still
    /// arrives as an ATM deposit when somebody banks it.
    /// </summary>
    public void RecordCash(NetUserId? user, int? slot, WGBankLedgerKind kind, int amount, string source)
    {
        if (amount <= 0)
            return;

        _dump.Cash(user, slot, kind, amount, source);
        if (user is not { } seller || slot is not { } played || _prefs.GetPreferencesOrNull(seller) is not { } prefs
            || !prefs.Characters.TryGetValue(played, out var character) || character is not HumanoidCharacterProfile profile)
            return;

        var note = Loc.GetString("wg-bank-ledger-note-cash-printed",
            ("amount", amount.ToString("N0", CultureInfo.InvariantCulture)), ("source", source));
        Enqueue(new WGBankLedgerWrite(seller.UserId, played, Stamp(), kind, 0, profile.BankBalance, Storable(note)));
    }
}
