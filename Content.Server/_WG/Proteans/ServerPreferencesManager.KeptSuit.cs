using Content.Shared._WG.Proteans;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Settles the kept suit of a profile a client saved, as <see cref="SettleAugments"/> does augments: what it owns
    /// only comes from the stored profile; a suit or plate no longer asked for is sold back for the augments' refund
    /// share, then one asked for is bought from the bank if the balance covers it, and dropped otherwise. A dropped
    /// purchase validates the profile again, so a loadout that brings the suit goes with it.
    /// </summary>
    /// <returns>Whether the client's copy is out of date.</returns>
    private bool SettleKeptSuit(NetUserId userId,
        ICommonSession session,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored)
    {
        if (!_protos.TryIndex(WGKeptSuitRules.Shop, out var shop))
            return false;

        var sent = profile.KeptSuit;
        var settled = WGKeptSuitRules.Settle(sent, stored?.KeptSuit, profile.BankBalance, shop);
        if (!settled.Changed)
            return false;

        if (settled.Spent > 0)
            _sawmill.Info($"User {userId} bought a kept suit or plates on {profile.Name} for {settled.Spent}.");
        if (settled.Refunded > 0)
            _sawmill.Info($"User {userId} sold a kept suit or plates off {profile.Name} for {settled.Refunded}.");

        profile = profile.WithBankBalance(settled.Balance).WithKeptSuit(settled.Suit);
        if (sent.Wanted != settled.Suit.Wanted || sent.Plates.Count != settled.Suit.Plates.Count)
            profile.EnsureValid(session, _dependencies);

        return true;
    }
}
