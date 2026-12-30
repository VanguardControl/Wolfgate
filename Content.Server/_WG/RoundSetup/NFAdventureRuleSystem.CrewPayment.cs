using Robust.Shared.Network;

namespace Content.Server._NF.GameRule;

/// <summary>
/// A crew ship is paid for in the lobby, before the payer's starting balance is noted. The share is added back to that
/// balance so the round-end summary shows it as spent. Only the summary's figure changes; no money moves.
/// </summary>
public sealed partial class NFAdventureRuleSystem
{
    /// <summary>Shares paid by members who haven't spawned since, by player.</summary>
    private readonly Dictionary<NetUserId, int> _wgCrewPaid = new();

    /// <summary>Notes what a player paid for a crew ship, once the purchase can no longer be refunded.</summary>
    public void WgNoteCrewPayment(NetUserId user, int amount)
    {
        _wgCrewPaid[user] = _wgCrewPaid.GetValueOrDefault(user) + amount;

        // The leader is aboard by now; the others get theirs as they spawn.
        if (_player.TryGetSessionById(user, out var session) && session.AttachedEntity is { } body
            && _players.TryGetValue(body, out var info) && info.UserId == user)
            WgCountCrewPayment(info);
    }

    /// <summary>Counts a player's outstanding share against one body, once.</summary>
    private void WgCountCrewPayment(PlayerRoundBankInformation info)
    {
        if (_wgCrewPaid.Remove(info.UserId, out var paid))
            info.StartBalance = (int) Math.Min((long) info.StartBalance + paid, int.MaxValue);
    }
}
