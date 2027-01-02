using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.Cathedral;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Puts a character's death on the Wall of Names: one row per character per round, counting deaths.</summary>
    Task RecordCathedralDeathAsync(string name, int round, string cause, CancellationToken cancel = default);

    /// <summary>Marks a character's name on the Wall with how they were lost this round, adding it if it isn't there.</summary>
    Task SetCathedralFateAsync(string name, int round, WGFate fate, string cause, CancellationToken cancel = default);

    /// <summary>One page of the Wall, newest round first, optionally narrowed to names containing the query.</summary>
    Task<(List<WGFallenEntry> Names, int Total)> GetCathedralNamesAsync(int page, int size, string query, CancellationToken cancel = default);

    /// <summary>Everybody who was lost before a round and isn't of the Choir, once each, the first of them first. If there are more than are asked for it is the latest.</summary>
    Task<List<string>> GetCathedralLostAsync(int before, int most, CancellationToken cancel = default);

    /// <summary>Whether a name is on the Wall, whatever its capitals.</summary>
    Task<bool> HasCathedralNameAsync(string name, CancellationToken cancel = default);

    /// <summary>Takes a name off the Wall: whoever it belongs to has come home. It is back on it if they are lost again.</summary>
    Task SetCathedralHomeAsync(string name, CancellationToken cancel = default);

    /// <summary>Writes down what the Shard remembers of a round, in place of anything written for it before, and drops rounds long past. A side server writes nothing.</summary>
    Task SaveCathedralMarksAsync(int round, List<(string Kind, string Value)> marks, CancellationToken cancel = default);

    /// <summary>What was written for the last round before one, if it was written since a date; empty otherwise.</summary>
    Task<List<(string Kind, string Value)>> GetCathedralMarksAsync(int before, DateTime since, CancellationToken cancel = default);

    /// <summary>Drops what is remembered of one kind, in any round, that begins with a text, whatever its capitals.</summary>
    Task RemoveCathedralMarksAsync(string kind, string start, CancellationToken cancel = default);

    /// <summary>Drops everything the Shard remembers. On a side server this does nothing.</summary>
    Task ClearCathedralMarksAsync(CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task RecordCathedralDeathAsync(string name, int round, string cause, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RecordCathedralDeathAsync(name, round, cause, cancel));
    }

    public Task SetCathedralFateAsync(string name, int round, WGFate fate, string cause, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetCathedralFateAsync(name, round, fate, cause, cancel));
    }

    public Task<(List<WGFallenEntry> Names, int Total)> GetCathedralNamesAsync(int page, int size, string query, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetCathedralNamesAsync(page, size, query, cancel));
    }

    public Task<List<string>> GetCathedralLostAsync(int before, int most, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetCathedralLostAsync(before, most, cancel));
    }

    public Task<bool> HasCathedralNameAsync(string name, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.HasCathedralNameAsync(name, cancel));
    }

    public Task SetCathedralHomeAsync(string name, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetCathedralHomeAsync(name, cancel));
    }

    public Task SaveCathedralMarksAsync(int round, List<(string Kind, string Value)> marks, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveCathedralMarksAsync(round, marks, cancel));
    }

    public Task<List<(string Kind, string Value)>> GetCathedralMarksAsync(int before, DateTime since, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetCathedralMarksAsync(before, since, cancel));
    }

    public Task RemoveCathedralMarksAsync(string kind, string start, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveCathedralMarksAsync(kind, start, cancel));
    }

    public Task ClearCathedralMarksAsync(CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ClearCathedralMarksAsync(cancel));
    }
}

public abstract partial class ServerDbBase
{
    /// <summary>A text cut to what its column holds, without what Postgres refuses: a zero, or half of a character.</summary>
    private static string CathedralText(string text, int most)
    {
        var builder = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == 0)
                continue;

            if (builder.Length + rune.Utf16SequenceLength > most)
                break;

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    public async Task RecordCathedralDeathAsync(string name, int round, string cause, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        name = CathedralText(name, 64);
        cause = CathedralText(cause, 64);

        var entry = await db.DbContext.WolfgateCathedralName
            .SingleOrDefaultAsync(n => n.RoundId == round && n.CharacterName == name, cancel);
        if (entry == null)
        {
            entry = new WolfgateCathedralName { CharacterName = name, RoundId = round };
            db.DbContext.WolfgateCathedralName.Add(entry);
        }

        entry.Deaths++;
        entry.Cause = cause;
        entry.Died = DateTime.UtcNow;
        entry.CameHome = null;
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task SetCathedralHomeAsync(string name, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var lower = CathedralText(name, 64).ToLower();
        foreach (var entry in await db.DbContext.WolfgateCathedralName.Where(n => n.CharacterName.ToLower() == lower && n.CameHome == null).ToListAsync(cancel))
        {
            entry.CameHome = DateTime.UtcNow;
        }

        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task SetCathedralFateAsync(string name, int round, WGFate fate, string cause, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        name = CathedralText(name, 64);
        cause = CathedralText(cause, 64);

        var entry = await db.DbContext.WolfgateCathedralName
            .SingleOrDefaultAsync(n => n.RoundId == round && n.CharacterName == name, cancel);
        if (entry == null)
        {
            entry = new WolfgateCathedralName { CharacterName = name, RoundId = round, Cause = cause, Died = DateTime.UtcNow };
            db.DbContext.WolfgateCathedralName.Add(entry);
        }

        entry.Fate = (int) fate;
        entry.CameHome = null;
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<(List<WGFallenEntry> Names, int Total)> GetCathedralNamesAsync(int page, int size, string query, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var names = db.DbContext.WolfgateCathedralName.Where(n => n.CameHome == null);
        query = CathedralText(query, 64);
        if (!string.IsNullOrWhiteSpace(query))
            names = names.Where(n => n.CharacterName.ToLower().Contains(query.ToLower()));

        var total = await names.CountAsync(cancel);
        var rows = await names
            .OrderByDescending(n => n.RoundId)
            .ThenByDescending(n => n.Died)
            .Skip(page * size)
            .Take(size)
            .ToListAsync(cancel);

        return (rows.Select(n => new WGFallenEntry(n.CharacterName, n.RoundId, n.Cause, n.Deaths,
            n.Died.ToString("yyyy-MM-dd"), (WGFate) n.Fate)).ToList(), total);
    }

    public async Task<List<string>> GetCathedralLostAsync(int before, int most, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var names = await db.DbContext.WolfgateCathedralName
            .Where(n => n.CameHome == null && n.RoundId < before && n.Fate != (int) WGFate.Choir)
            .GroupBy(n => n.CharacterName)
            .OrderByDescending(name => name.Min(n => n.Id))
            .Select(name => name.Key)
            .Take(most)
            .ToListAsync(cancel);
        names.Reverse();
        return names;
    }

    public async Task<bool> HasCathedralNameAsync(string name, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var lower = CathedralText(name, 64).ToLower();
        return await db.DbContext.WolfgateCathedralName.AnyAsync(n => n.CameHome == null && n.CharacterName.ToLower() == lower, cancel);
    }

    /// <summary>The rounds whose marks are kept.</summary>
    private const int CathedralRounds = 50;

    /// <summary>Of two servers on one database only the main one's rounds are remembered: its next Shard would take the other's for its own.</summary>
    private bool CathedralForgets => WGSide?.IsSide == true;

    public async Task SaveCathedralMarksAsync(int round, List<(string Kind, string Value)> marks, CancellationToken cancel = default)
    {
        if (CathedralForgets)
            return;

        await using var db = await GetDb(cancel);
        var table = db.DbContext.WolfgateCathedralMark;
        table.RemoveRange(await table.Where(mark => mark.RoundId == round || mark.RoundId < round - CathedralRounds).ToListAsync(cancel));
        var now = DateTime.UtcNow;
        foreach (var (kind, value) in marks)
        {
            table.Add(new WolfgateCathedralMark { RoundId = round, Saved = now, Kind = kind, Value = CathedralText(value, 128) });
        }

        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<(string Kind, string Value)>> GetCathedralMarksAsync(int before, DateTime since, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var table = db.DbContext.WolfgateCathedralMark;
        var last = await table.Where(mark => mark.RoundId < before).MaxAsync(mark => (int?) mark.RoundId, cancel);
        var marks = await table.Where(mark => mark.RoundId == last && mark.Saved >= since).OrderBy(mark => mark.Id).ToListAsync(cancel);
        return marks.Select(mark => (mark.Kind, mark.Value)).ToList();
    }

    public async Task RemoveCathedralMarksAsync(string kind, string start, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var lower = CathedralText(start, 128).ToLower();
        var table = db.DbContext.WolfgateCathedralMark;
        table.RemoveRange(await table.Where(mark => mark.Kind == kind && mark.Value.ToLower().StartsWith(lower)).ToListAsync(cancel));
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task ClearCathedralMarksAsync(CancellationToken cancel = default)
    {
        if (CathedralForgets)
            return;

        await using var db = await GetDb(cancel);
        db.DbContext.WolfgateCathedralMark.RemoveRange(await db.DbContext.WolfgateCathedralMark.ToListAsync(cancel));
        await db.DbContext.SaveChangesAsync(cancel);
    }
}
