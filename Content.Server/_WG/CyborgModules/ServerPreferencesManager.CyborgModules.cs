using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.CyborgModules;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Settles the cyborg modules of a profile a client saved. What it owns only comes from the stored profile: first
    /// the sales are paid out, then the orders are bought if the bank covers them. A module already owned is never
    /// bought again, and one no longer owned never sold again, so a repeated save changes nothing.
    /// </summary>
    /// <param name="sent">The profile as the client sent it.</param>
    /// <param name="profile">The profile settled so far, whose balance is the character's.</param>
    /// <returns>Whether the client's copy is out of date.</returns>
    private bool SettleCyborgModules(NetUserId userId,
        int character,
        HumanoidCharacterProfile sent,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        var modules = _entityManager.System<WGCyborgModuleSystem>();
        var held = _entityManager.System<BankSystem>().ViperHold(userId, character);
        var owned = stored?.CyborgModules.ToList() ?? new();
        var balance = profile.BankBalance;

        foreach (var id in sent.CyborgModuleSales)
        {
            if (!_protos.TryIndex(id, out var sold) || !owned.Remove(id))
                continue;

            var refund = modules.Sell(new WGAugmentOwner(userId, character), id) ? WGCyborgModuleRules.Refund(sold) : 0;
            balance += refund;
            _sawmill.Info($"User {userId} sold cyborg module {id} off {profile.Name} for {refund}.");
            WgCharge(charges, profile.Name, Loc.GetString(sold.Name), refund, balance);
        }

        foreach (var id in sent.CyborgModuleOrder)
        {
            if (!_protos.TryIndex(id, out var bought) || owned.Contains(id) || balance - held < bought.Price)
                continue;

            balance -= bought.Price;
            owned.Add(id);
            _sawmill.Info($"User {userId} bought cyborg module {id} on {profile.Name} for {bought.Price}.");
            WgCharge(charges, profile.Name, Loc.GetString(bought.Name), -bought.Price, balance);
        }

        profile = profile.WithBankBalance(balance).WithCyborgModules(owned, sent.CyborgModulesFitted);
        return sent.CyborgModuleOrder.Count > 0
               || sent.CyborgModuleSales.Count > 0
               || !owned.ToHashSet().SetEquals(sent.CyborgModules)
               || !profile.CyborgModulesFitted.SequenceEqual(sent.CyborgModulesFitted);
    }
}
