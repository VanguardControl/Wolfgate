using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>Takes a balance change whose save failed back out of the cached profile, keeping any change made since.</summary>
    void UndoBankChange(NetUserId user, int slot, int change);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public void UndoBankChange(NetUserId user, int slot, int change)
    {
        if (!_cachedPlayerPrefs.TryGetValue(user, out var data) || data.Prefs is not { } prefs
            || prefs.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile)
            return;

        var profiles = new Dictionary<int, ICharacterProfile>(prefs.Characters)
        {
            [slot] = profile.WithBankBalance(Math.Max(0, profile.BankBalance - change)),
        };
        data.Prefs = new PlayerPreferences(profiles, prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
    }
}
