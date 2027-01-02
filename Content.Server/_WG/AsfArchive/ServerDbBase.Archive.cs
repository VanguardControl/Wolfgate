using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>The newest reports in the ASF archive, newest first.</summary>
    public async Task<List<WolfgateArchiveReport>> GetArchiveReportsAsync(int count, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateArchiveReport.AsNoTracking()
            .OrderByDescending(r => r.Id)
            .Take(count)
            .ToListAsync(cancel);
    }

    /// <summary>Every report of a player in the archive, newest first, for staff.</summary>
    public async Task<List<WolfgateArchiveReport>> GetPlayerArchiveReportsAsync(Guid user, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateArchiveReport.AsNoTracking()
            .Where(r => r.UserId == user)
            .OrderByDescending(r => r.Id)
            .ToListAsync(cancel);
    }

    /// <summary>Adds a report to the archive and returns its number.</summary>
    public async Task<int> AddArchiveReportAsync(WolfgateArchiveReport report, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        db.DbContext.WolfgateArchiveReport.Add(report);
        await db.DbContext.SaveChangesAsync(cancel);
        return report.Id;
    }

    /// <summary>Deletes a report and returns it, or null when there is none.</summary>
    public async Task<WolfgateArchiveReport?> DeleteArchiveReportAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var report = await db.DbContext.WolfgateArchiveReport.SingleOrDefaultAsync(r => r.Id == id, cancel);
        if (report == null)
            return null;

        db.DbContext.WolfgateArchiveReport.Remove(report);
        await db.DbContext.SaveChangesAsync(cancel);
        return report;
    }
}
