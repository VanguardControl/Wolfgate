using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>
    /// Changes one of a player's characters, online or not. A pending contract payment is waited for first, so the profile
    /// <paramref name="edit"/> gets has its balance. A save that fails is thrown.
    /// </summary>
    /// <param name="edit">Called once. Returns the changed profile, or null to leave it alone.</param>
    /// <returns>Whether it was changed.</returns>
    Task<bool> EditProfile(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task<bool> EditProfile(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        await WaitForViperPayment(user);
        if (_cachedPlayerPrefs.TryGetValue(user, out var data) && data.Prefs is { } prefs)
        {
            if (prefs.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile || edit(profile) is not { } changed)
                return false;

            // With no payment pending, this updates the cached profile before it first waits.
            await SetProfile(user, slot, changed);
            return true;
        }

        var bank = _entityManager.System<BankSystem>();
        PlayerPreferences? stored;
        int payments;
        do
        {
            // A payment made during the read may not be in it.
            await WaitForViperPayment(user);
            payments = bank.ViperPaymentsStarted;
            stored = await _db.GetPlayerPreferencesAsync(user, default);
        } while (payments != bank.ViperPaymentsStarted);

        if (stored?.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile offline || edit(offline) is not { } saved)
            return false;

        await _db.SaveCharacterSlotAsync(user, saved, slot);
        return true;
    }
}
