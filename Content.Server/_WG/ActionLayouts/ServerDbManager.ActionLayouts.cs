using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.ActionLayouts;
using Content.Server._WG.ProfileSaves;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Every action bar order a player has saved, as stored. Waits for that player's writes still running.</summary>
    Task<List<WGStoredActionLayout>> GetActionLayoutsAsync(Guid userId, CancellationToken cancel = default);

    /// <summary>Saves a player's action bar order for one layout key, replacing the one they had.</summary>
    Task SaveActionLayoutAsync(Guid userId, string key, string data, CancellationToken cancel = default);

    /// <summary>Deletes a player's saved orders under these keys, if there are any.</summary>
    Task DeleteActionLayoutsAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    /// <summary>
    /// Keeps one player's reads and writes of their orders in the order asked for, so an older order never lands
    /// after a newer one and a quick reconnect never reads past a write.
    /// </summary>
    private readonly WGUserWriteQueue _wgActionLayouts = new();

    public async Task<List<WGStoredActionLayout>> GetActionLayoutsAsync(Guid userId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        var rows = new List<WGStoredActionLayout>();
        await _wgActionLayouts.Run(new NetUserId(userId),
            async () => rows = await RunDbCommand(() => _db.GetActionLayoutsAsync(userId, cancel)));
        return rows;
    }

    public Task SaveActionLayoutAsync(Guid userId, string key, string data, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return _wgActionLayouts.Run(new NetUserId(userId),
            () => RunDbCommand(() => _db.SaveActionLayoutAsync(userId, key, data, cancel)));
    }

    public Task DeleteActionLayoutsAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return _wgActionLayouts.Run(new NetUserId(userId),
            () => RunDbCommand(() => _db.DeleteActionLayoutsAsync(userId, keys, cancel)));
    }
}
