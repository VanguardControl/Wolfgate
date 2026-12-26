using Content.Server._WG.Proteans;
using Content.Shared._WG.Proteans;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Settles the bonded suit of a profile a client saved, as <see cref="SettleAugments"/> does augments: what it owns
    /// only comes from the stored profile; a suit or plate no longer asked for is sold back for the augments' refund
    /// share, then one asked for is bought from the bank if the balance covers it, and dropped otherwise. A dropped
    /// purchase validates the profile again, so a loadout that brings the suit goes with it. While the character is in
    /// the round nothing is sold: the suit and plates taken off stay owned and the rest of the profile saves as usual.
    /// What it cost and paid goes in the bank ledger through <paramref name="charges"/>.
    /// </summary>
    /// <returns>Whether the client's copy is out of date.</returns>
    private bool SettleBondedSuit(NetUserId userId,
        int slot,
        ICommonSession session,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        if (!_protos.TryIndex(WGBondedSuitRules.Shop, out var shop))
            return false;

        var sent = profile.BondedSuit;
        var inRound = _entityManager.System<WGBondedSuitSystem>().InRound(new WGBondedSuitOwner(userId, slot));
        var settled = WGBondedSuitRules.Settle(sent, stored?.BondedSuit, profile.BankBalance, shop, inRound);
        if (!settled.Changed)
            return false;

        if (settled.Spent > 0)
            _sawmill.Info($"User {userId} bought a bonded suit or plates on {profile.Name} for {settled.Spent}.");
        if (settled.Refunded > 0)
            _sawmill.Info($"User {userId} sold a bonded suit or plates off {profile.Name} for {settled.Refunded}.");

        var note = Loc.GetString("wg-bank-ledger-note-bonded-suit");
        WgCharge(charges, profile.Name, note, settled.Refunded, settled.Balance + settled.Spent);
        WgCharge(charges, profile.Name, note, -settled.Spent, settled.Balance);

        profile = profile.WithBankBalance(settled.Balance).WithBondedSuit(settled.Suit);
        if (sent.Wanted != settled.Suit.Wanted || sent.Plates.Count != settled.Suit.Plates.Count)
            profile.EnsureValid(session, _dependencies);

        return true;
    }
}
