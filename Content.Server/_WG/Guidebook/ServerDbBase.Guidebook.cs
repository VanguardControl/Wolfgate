using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Guidebook settings, page totals, ratings and suggested page edits.
public abstract partial class ServerDbBase
{
    private const int WGGuideTermLength = 64;

    public async Task<string?> GetGuidebookPlayerDataAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateGuidebookPlayer
            .Where(p => p.PlayerUserId == userId)
            .Select(p => p.Data)
            .SingleOrDefaultAsync(cancel);
    }

    public async Task SaveGuidebookPlayerDataAsync(Guid userId, string data, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        Task<int> Update()
        {
            return ctx.WolfgateGuidebookPlayer
                .Where(p => p.PlayerUserId == userId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Data, data)
                    .SetProperty(p => p.Saved, now), cancel);
        }

        if (await Update() > 0)
            return;

        var entry = new WolfgateGuidebookPlayer { PlayerUserId = userId, Data = data, Saved = now };
        ctx.WolfgateGuidebookPlayer.Add(entry);
        try
        {
            await ctx.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException)
        {
            // Another server made the row first.
            ctx.Entry(entry).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            await Update();
        }
    }

    public async Task AddGuidebookPageStatsAsync(DateTime day, IReadOnlyCollection<WGGuidePageStatDelta> deltas,
        CancellationToken cancel = default)
    {
        day = WGGuideDay(day);
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        foreach (var delta in deltas)
        {
            Task<int> Update()
            {
                return ctx.WolfgateGuidebookPageStat
                    .Where(s => s.Day == day && s.Page == delta.Page)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.Views, s => s.Views + delta.Views)
                        .SetProperty(s => s.UniquePlayers, s => s.UniquePlayers + delta.UniquePlayers)
                        .SetProperty(s => s.Seconds, s => s.Seconds + delta.Seconds), cancel);
            }

            if (await Update() > 0)
                continue;

            var row = new WolfgateGuidebookPageStat
            {
                Day = day,
                Page = delta.Page,
                Views = delta.Views,
                UniquePlayers = delta.UniquePlayers,
                Seconds = delta.Seconds,
            };
            ctx.WolfgateGuidebookPageStat.Add(row);
            try
            {
                await ctx.SaveChangesAsync(cancel);
            }
            catch (DbUpdateException)
            {
                // Another server made the row first; add to it instead.
                ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
                await Update();
            }
        }
    }

    public async Task<List<WGGuidePageStatRow>> GetGuidebookPageStatsAsync(DateTime from, DateTime to, string? page = null,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        to = WGGuideDay(to);
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookPageStat
            .AsNoTracking()
            .Where(s => s.Day >= from && s.Day <= to && (page == null || s.Page == page))
            .OrderBy(s => s.Day)
            .ThenBy(s => s.Page)
            .ToListAsync(cancel);

        return rows
            .Select(s => new WGGuidePageStatRow(NormalizeDatabaseTime(s.Day), s.Page, s.Views, s.UniquePlayers, s.Seconds))
            .ToList();
    }

    public async Task AddGuidebookSearchMissesAsync(DateTime day, IReadOnlyDictionary<string, int> counts,
        CancellationToken cancel = default)
    {
        day = WGGuideDay(day);
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        foreach (var (rawTerm, count) in counts)
        {
            if (string.IsNullOrEmpty(rawTerm))
                continue;

            var term = rawTerm.Length > WGGuideTermLength ? rawTerm[..WGGuideTermLength] : rawTerm;

            Task<int> Update()
            {
                return ctx.WolfgateGuidebookSearchMiss
                    .Where(m => m.Day == day && m.Term == term)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(m => m.Count, m => m.Count + count), cancel);
            }

            if (await Update() > 0)
                continue;

            var row = new WolfgateGuidebookSearchMiss { Day = day, Term = term, Count = count };
            ctx.WolfgateGuidebookSearchMiss.Add(row);
            try
            {
                await ctx.SaveChangesAsync(cancel);
            }
            catch (DbUpdateException)
            {
                // Another server made the row first; add to it instead.
                ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
                await Update();
            }
        }
    }

    public async Task<List<WGGuideSearchMissTotal>> GetGuidebookSearchMissesAsync(DateTime from, DateTime to, int limit,
        CancellationToken cancel = default)
    {
        from = WGGuideDay(from);
        to = WGGuideDay(to);
        await using var db = await GetDb(cancel);

        var totals = await db.DbContext.WolfgateGuidebookSearchMiss
            .Where(m => m.Day >= from && m.Day <= to)
            .GroupBy(m => m.Term)
            .Select(g => new { Term = g.Key, Count = g.Sum(m => m.Count) })
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Term)
            .Take(limit)
            .ToListAsync(cancel);

        return totals.Select(t => new WGGuideSearchMissTotal(t.Term, t.Count)).ToList();
    }

    public async Task SetGuidebookRatingAsync(Guid userId, string page, string pageHash, bool helpful, string? reason,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        Task<int> Update()
        {
            return ctx.WolfgateGuidebookRating
                .Where(r => r.PlayerUserId == userId && r.Page == page)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.PageHash, pageHash)
                    .SetProperty(r => r.Helpful, helpful)
                    .SetProperty(r => r.Reason, reason)
                    .SetProperty(r => r.Time, now), cancel);
        }

        if (await Update() > 0)
            return;

        var row = new WolfgateGuidebookRating
        {
            PlayerUserId = userId,
            Page = page,
            PageHash = pageHash,
            Helpful = helpful,
            Reason = reason,
            Time = now,
        };
        ctx.WolfgateGuidebookRating.Add(row);
        try
        {
            await ctx.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException)
        {
            // The same player voted from another server in the meantime; the later vote wins.
            ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            await Update();
        }
    }

    public async Task<WGGuideRating?> GetGuidebookRatingAsync(Guid userId, string page, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var row = await db.DbContext.WolfgateGuidebookRating
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.PlayerUserId == userId && r.Page == page, cancel);

        return row == null ? null : new WGGuideRating(row.PageHash, row.Helpful, row.Reason, NormalizeDatabaseTime(row.Time));
    }

    public async Task<List<WGGuideRatingTotal>> GetGuidebookRatingTotalsAsync(string? page = null, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var groups = await db.DbContext.WolfgateGuidebookRating
            .Where(r => page == null || r.Page == page)
            .GroupBy(r => new { r.Page, r.PageHash, r.Helpful, r.Reason })
            .Select(g => new { g.Key.Page, g.Key.PageHash, g.Key.Helpful, g.Key.Reason, Count = g.Count() })
            .ToListAsync(cancel);

        var totals = new Dictionary<(string Page, string Hash), WGGuideRatingTotal>();
        foreach (var group in groups)
        {
            var key = (group.Page, group.PageHash);
            if (!totals.TryGetValue(key, out var total))
            {
                total = new WGGuideRatingTotal(group.Page, group.PageHash, 0, 0, new Dictionary<string, int>());
                totals[key] = total;
            }

            total = group.Helpful
                ? total with { Yes = total.Yes + group.Count }
                : total with { No = total.No + group.Count };

            if (!group.Helpful && group.Reason != null)
            {
                total.Reasons.TryGetValue(group.Reason, out var reasons);
                total.Reasons[group.Reason] = reasons + group.Count;
            }

            totals[key] = total;
        }

        return totals.Values
            .OrderBy(t => t.Page, StringComparer.Ordinal)
            .ThenBy(t => t.PageHash, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<int> AddGuidebookRevisionAsync(WolfgateGuidebookRevision revision, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        db.DbContext.WolfgateGuidebookRevision.Add(revision);
        await db.DbContext.SaveChangesAsync(cancel);
        return revision.Id;
    }

    public async Task<WGGuideRevision?> GetGuidebookRevisionAsync(int id, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var row = await db.DbContext.WolfgateGuidebookRevision
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id, cancel);

        if (row == null)
            return null;

        return new WGGuideRevision(row.Id, row.Page, row.AuthorUserId, row.AuthorName, row.BaseHash, row.Text, row.Summary,
            row.Status, row.ReviewerUserId, row.ReviewerName, row.ReviewNote, NormalizeDatabaseTime(row.Created),
            NormalizeDatabaseTime(row.Reviewed), row.Live);
    }

    public async Task<List<WGGuideRevisionSummary>> GetGuidebookRevisionsAsync(string? status, string? page, int limit,
        CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => (status == null || r.Status == status) && (page == null || r.Page == page))
            .OrderByDescending(r => r.Id)
            .Take(limit)
            .Select(r => new
            {
                r.Id, r.Page, r.AuthorUserId, r.AuthorName, r.BaseHash, r.Summary, r.Status, r.ReviewerName,
                r.Created, r.Reviewed, r.Live,
            })
            .ToListAsync(cancel);

        return rows
            .Select(r => new WGGuideRevisionSummary(r.Id, r.Page, r.AuthorUserId, r.AuthorName, r.BaseHash, r.Summary, r.Status,
                r.ReviewerName, NormalizeDatabaseTime(r.Created), NormalizeDatabaseTime(r.Reviewed), r.Live))
            .ToList();
    }

    public async Task<int> CountGuidebookRevisionsSinceAsync(Guid authorUserId, DateTime since, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookRevision
            .CountAsync(r => r.AuthorUserId == authorUserId && r.Created > since, cancel);
    }

    public async Task<bool> SetGuidebookRevisionStatusAsync(int id, string status, Guid? reviewerUserId, string? reviewerName,
        string? note, DateTime reviewed, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var changed = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, status)
                .SetProperty(r => r.ReviewerUserId, reviewerUserId)
                .SetProperty(r => r.ReviewerName, reviewerName)
                .SetProperty(r => r.ReviewNote, note)
                .SetProperty(r => r.Reviewed, (DateTime?) reviewed), cancel);

        return changed > 0;
    }

    public async Task<bool> SetGuidebookRevisionLiveAsync(int id, bool live, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        await using var transaction = await ctx.Database.BeginTransactionAsync(cancel);

        var page = await ctx.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .Select(r => r.Page)
            .SingleOrDefaultAsync(cancel);

        if (page == null)
            return false;

        if (live)
        {
            await ctx.WolfgateGuidebookRevision
                .Where(r => r.Page == page && r.Live && r.Id != id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Live, false), cancel);
        }

        await ctx.WolfgateGuidebookRevision
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Live, live), cancel);

        await transaction.CommitAsync(cancel);
        return true;
    }

    public async Task<List<WGGuideLiveRevision>> GetGuidebookLiveRevisionsAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Live)
            .OrderBy(r => r.Page)
            .Select(r => new WGGuideLiveRevision(r.Id, r.Page, r.Text, r.BaseHash))
            .ToListAsync(cancel);
    }

    public async Task<List<WGGuideRevisionAuthor>> GetGuidebookRevisionAuthorsAsync(string page, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var authors = await db.DbContext.WolfgateGuidebookRevision
            .Where(r => r.Page == page
                && (r.Status == WGGuideRevisionStatus.Approved || r.Status == WGGuideRevisionStatus.Merged))
            .GroupBy(r => r.AuthorUserId)
            .Select(g => new { UserId = g.Key, Name = g.Max(r => r.AuthorName), First = g.Min(r => r.Id) })
            .OrderBy(a => a.First)
            .ToListAsync(cancel);

        return authors.Select(a => new WGGuideRevisionAuthor(a.UserId, a.Name ?? string.Empty)).ToList();
    }

    /// <summary>Midnight UTC of the day a time falls on, as the daily tables store it.</summary>
    private static DateTime WGGuideDay(DateTime time)
    {
        if (time.Kind == DateTimeKind.Local)
            time = time.ToUniversalTime();

        return DateTime.SpecifyKind(time.Date, DateTimeKind.Utc);
    }
}
