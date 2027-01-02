using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>The newest reports in the ASF archive, newest first.</summary>
    Task<List<WolfgateArchiveReport>> GetArchiveReportsAsync(int count, CancellationToken cancel = default);

    /// <summary>Every report of a player in the archive, newest first, for staff.</summary>
    Task<List<WolfgateArchiveReport>> GetPlayerArchiveReportsAsync(Guid user, CancellationToken cancel = default);

    /// <summary>Adds a report to the archive and returns its number.</summary>
    Task<int> AddArchiveReportAsync(WolfgateArchiveReport report, CancellationToken cancel = default);

    /// <summary>Deletes a report and returns it, or null when there is none.</summary>
    Task<WolfgateArchiveReport?> DeleteArchiveReportAsync(int id, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<WolfgateArchiveReport>> GetArchiveReportsAsync(int count, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetArchiveReportsAsync(count, cancel));
    }

    public Task<List<WolfgateArchiveReport>> GetPlayerArchiveReportsAsync(Guid user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerArchiveReportsAsync(user, cancel));
    }

    public Task<int> AddArchiveReportAsync(WolfgateArchiveReport report, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddArchiveReportAsync(report, cancel));
    }

    public Task<WolfgateArchiveReport?> DeleteArchiveReportAsync(int id, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteArchiveReportAsync(id, cancel));
    }
}
