using System.Threading.Tasks;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    /// <summary>
    /// Saves an offline character's new balance. If the save fails, the change is taken back out of the cached profile, so
    /// trying again doesn't apply it twice.
    /// </summary>
    private async Task WgSaveBalance(NetUserId user, int slot, HumanoidCharacterProfile saved, int change)
    {
        var before = WgCachedProfile(user, slot);
        var save = _prefsManager.SetProfile(user, slot, saved);
        // A save can also fail before it reaches the cache, which leaves nothing to take back.
        var applied = !ReferenceEquals(WgCachedProfile(user, slot), before);
        try
        {
            await save;
        }
        catch
        {
            if (applied)
                _prefsManager.UndoBankChange(user, slot, change);
            throw;
        }
    }

    private ICharacterProfile? WgCachedProfile(NetUserId user, int slot)
    {
        return _prefsManager.TryGetCachedPreferences(user, out var prefs) ? prefs.Characters.GetValueOrDefault(slot) : null;
    }
}
