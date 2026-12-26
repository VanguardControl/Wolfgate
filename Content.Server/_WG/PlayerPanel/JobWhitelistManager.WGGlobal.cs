using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Players.JobWhitelist;

public sealed partial class JobWhitelistManager
{
    /// <summary>
    /// Sets the whitelist for every role and waits until it is stored, where the other two return at once. Whether the
    /// database has it now; an error from the database is thrown.
    /// </summary>
    public async Task<bool> WGSetGlobalWhitelist(NetUserId player, bool on)
    {
        if (on)
            await _db.AddToWhitelistAsync(player);
        else
            await _db.RemoveFromWhitelistAsync(player);

        if (await _db.GetWhitelistStatusAsync(player) != on)
            return false;

        if (_globalWhitelists.ContainsKey(player))
            _globalWhitelists[player] = on;

        if (_player.TryGetSessionById(player, out var session))
            SendWhitelist(session);

        return true;
    }
}
