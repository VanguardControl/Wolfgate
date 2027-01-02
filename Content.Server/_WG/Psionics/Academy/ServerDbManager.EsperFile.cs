using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Every file on the Espers' register.</summary>
    Task<List<WolfgateEsperFile>> GetEsperFilesAsync(CancellationToken cancel = default);

    /// <summary>Writes a file over what was saved. False when the character no longer exists.</summary>
    Task<bool> SaveEsperFileAsync(WolfgateEsperFile file, CancellationToken cancel = default);

    /// <summary>Takes a character off the register.</summary>
    Task DeleteEsperFileAsync(int profileId, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateEsperFile>> GetEsperFilesAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetEsperFilesAsync(cancel));
    }

    public Task<bool> SaveEsperFileAsync(WolfgateEsperFile file, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveEsperFileAsync(file, cancel));
    }

    public Task DeleteEsperFileAsync(int profileId, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteEsperFileAsync(profileId, cancel));
    }
}
