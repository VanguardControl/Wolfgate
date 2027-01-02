using System.Threading.Tasks;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>Selects a character for a player who isn't in the round yet, as if they had done it themselves.</summary>
    Task WGSelect(ICommonSession player, int slot);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task WGSelect(ICommonSession player, int slot)
    {
        if (!_cachedPlayerPrefs.TryGetValue(player.UserId, out var data) || data is not { PrefsLoaded: true, Prefs: { } prefs }
            || prefs.SelectedCharacterIndex == slot || !prefs.Characters.ContainsKey(slot))
            return;

        data.Prefs = new PlayerPreferences(prefs.Characters, slot, prefs.AdminOOCColor);
        if (ShouldStorePrefs(player.Channel.AuthType))
            await _db.SaveSelectedCharacterIndexAsync(player.UserId, slot);
    }
}
