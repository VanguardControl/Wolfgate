using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.CyborgModules;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>
    /// Saves a profile whose cyborg modules staff changed. If the save fails and nothing else changed since, the profile goes
    /// back to what it was, so trying again doesn't apply it twice. The failure is thrown.
    /// </summary>
    Task SaveCyborgModules(NetUserId user, int slot, HumanoidCharacterProfile profile);
}

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Pays out the cyborg modules a client put up for sale, before anything is bought. Only what the stored profile owns
    /// is sold, so a sale sent twice pays once. A module out of its cyborg this shift can't be sold and stays owned.
    /// </summary>
    /// <param name="profile">The profile as the client sent it, which gets the balance after the sales.</param>
    /// <returns>The stored profile after the sales; null for a new character.</returns>
    private HumanoidCharacterProfile? SellCyborgModules(NetUserId userId,
        int character,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        if (stored == null || profile.CyborgModuleSales.Count == 0)
            return stored;

        var modules = _entityManager.System<WGCyborgModuleSystem>();
        var owned = stored.CyborgModules.ToList();
        var balance = profile.BankBalance;
        foreach (var id in profile.CyborgModuleSales)
        {
            if (!_protos.TryIndex(id, out var sold) || !owned.Contains(id) || !modules.TrySell(new WGAugmentOwner(userId, character), id))
                continue;

            owned.Remove(id);
            var refund = WGCyborgModuleRules.Refund(stored, sold);
            balance += refund;
            _sawmill.Info($"User {userId} sold cyborg module {id} off {profile.Name} for {refund}.");
            WgCharge(charges, profile.Name, Loc.GetString(sold.Name), refund, balance);
        }

        profile = profile.WithBankBalance(balance);
        return stored.WithBankBalance(balance).WithCyborgModules(owned, stored.CyborgModulesFitted);
    }

    /// <summary>
    /// Buys the cyborg modules a client ordered, out of what the augments left, as far as the bank covers them. One already
    /// owned is never bought again.
    /// </summary>
    /// <param name="sent">The profile as the client sent it.</param>
    /// <param name="profile">The profile settled so far, whose balance is the character's.</param>
    /// <param name="stored">The stored profile after the sales.</param>
    /// <returns>Whether the client's copy is out of date.</returns>
    private bool BuyCyborgModules(NetUserId userId,
        int character,
        HumanoidCharacterProfile sent,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        var held = _entityManager.System<BankSystem>().ViperHold(userId, character);
        var owned = stored?.CyborgModules.ToList() ?? new();
        var free = stored?.CyborgModulesFree.ToList() ?? new();
        var balance = profile.BankBalance;

        // One that couldn't be sold is as it was.
        var fitted = sent.CyborgModulesFitted.ToList();
        if (stored != null)
            fitted.AddRange(sent.CyborgModuleSales.Where(id => owned.Contains(id) && stored.CyborgModulesFitted.Contains(id)));

        foreach (var id in sent.CyborgModuleOrder)
        {
            if (!_protos.TryIndex(id, out var bought) || owned.Contains(id) || balance - held < bought.Price)
                continue;

            balance -= bought.Price;
            owned.Add(id);
            _sawmill.Info($"User {userId} bought cyborg module {id} on {profile.Name} for {bought.Price}.");
            WgCharge(charges, profile.Name, Loc.GetString(bought.Name), -bought.Price, balance);
        }

        profile = profile.WithBankBalance(balance).WithCyborgModules(owned, fitted, free);
        return sent.CyborgModuleOrder.Count > 0
               || sent.CyborgModuleSales.Count > 0
               || !owned.ToHashSet().SetEquals(sent.CyborgModules)
               || !free.ToHashSet().SetEquals(sent.CyborgModulesFree)
               || !profile.CyborgModulesFitted.SequenceEqual(sent.CyborgModulesFitted);
    }

    /// <inheritdoc/>
    public async Task SaveCyborgModules(NetUserId user, int slot, HumanoidCharacterProfile profile)
    {
        _cachedPlayerPrefs.TryGetValue(user, out var data);
        var before = data?.Prefs;
        var save = SetProfile(user, slot, profile);
        var applied = data?.Prefs;
        try
        {
            await save;
        }
        catch when (data != null && !ReferenceEquals(applied, before) && ReferenceEquals(data.Prefs, applied))
        {
            data.Prefs = before;
            throw;
        }
    }
}
