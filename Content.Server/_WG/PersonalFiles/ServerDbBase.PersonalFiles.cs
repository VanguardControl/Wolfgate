using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.PersonalFiles;
using Content.Shared._WG.PersonalFiles;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Prototypes;

namespace Content.Server.Database;

// Personal files, and what others wrote in them.
public abstract partial class ServerDbBase
{
    /// <summary>
    /// The file of the character in a slot with the entries that are kept or still to decide on, or null when no character is
    /// saved there. Entries whose time to decide is over are deleted. Every arrival in the round runs it: the file and its entries
    /// are read one after the other, since a joined read would repeat the file's texts for each entry.
    /// </summary>
    public async Task<WGStoredPersonalFile?> GetPersonalFileAsync(Guid user, int slot, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var found = await PersonalFiles(ctx, user).SingleOrDefaultAsync(file => file.Slot == slot, cancel);
        if (found == null)
            return null;

        const int undecided = (int) WGFileEntryState.Undecided;
        const int kept = (int) WGFileEntryState.Kept;
        var profile = found.ProfileId;
        NormalizePersonalFile(found);
        found.Entries = await PersonalFileEntries(ctx,
            ctx.WolfgatePersonalFileEntry.Where(e => e.ProfileId == profile && (e.State == undecided || e.State == kept)), cancel);
        return found;
    }

    /// <summary>The files of all of a player's characters with every entry, for staff. Entries past their time are deleted here too.</summary>
    public async Task<List<WGStoredPersonalFile>> GetPlayerPersonalFilesAsync(Guid user, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var found = await PersonalFiles(ctx, user).OrderBy(file => file.Slot).ToListAsync(cancel);
        var entries = (await PersonalFileEntries(ctx, ctx.WolfgatePersonalFileEntry.Where(e => e.Profile.Preference.UserId == user), cancel))
            .ToLookup(entry => entry.ProfileId);
        foreach (var file in found)
        {
            NormalizePersonalFile(file);
            file.Entries = entries[file.ProfileId].ToList();
        }

        return found;
    }

    /// <summary>Saves what a player wrote for a character, unless staff don't let them.</summary>
    public async Task<WGPersonalFileResult> SavePersonalFileAsync(Guid user, WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var profile = file.ProfileId;
        if (!await ctx.Profile.AnyAsync(p => p.Id == profile && p.Preference.UserId == user, cancel))
            return WGPersonalFileResult.NotFound;

        if (await ctx.WolfgatePersonalFileLock.AnyAsync(l => l.PlayerUserId == user, cancel))
            return WGPersonalFileResult.Locked;

        await WritePersonalFile(ctx, file, cancel);
        return WGPersonalFileResult.Done;
    }

    /// <summary>Replaces the texts of a file for staff, whether or not the player is locked.</summary>
    public async Task ReplacePersonalFileAsync(WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await WritePersonalFile(db.DbContext, file, cancel);
    }

    /// <summary>Notes that a character is filed with a side, which keeps its copy from then on.</summary>
    public async Task AddPersonalFileSideAsync(int profile, ProtoId<WGFileSidePrototype> side, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var file = await ctx.WolfgatePersonalFile.SingleOrDefaultAsync(f => f.ProfileId == profile, cancel);
        if (file == null)
        {
            file = WGPersonalFileRows.ToRow(profile, new WGPersonalFileData());
            ctx.WolfgatePersonalFile.Add(file);
        }

        var sides = WGPersonalFileRows.FiledWith(file);
        if (!sides.Contains(side))
            sides.Add(side);

        file.FiledWith = WGPersonalFileRows.FiledWith(sides);
        await ctx.SaveChangesAsync(cancel);
    }

    /// <summary>
    /// Stops an account from writing files, or lets it again. It is no part of a file, so it holds for characters made later and
    /// outlives those deleted.
    /// </summary>
    public async Task LockPersonalFilesAsync(Guid user, bool locked, string staff, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        if (!locked)
        {
            await ctx.WolfgatePersonalFileLock.Where(l => l.PlayerUserId == user).ExecuteDeleteAsync(cancel);
            return;
        }

        if (await ctx.WolfgatePersonalFileLock.AnyAsync(l => l.PlayerUserId == user, cancel))
            return;

        ctx.WolfgatePersonalFileLock.Add(new WolfgatePersonalFileLock
        {
            PlayerUserId = user,
            LockedBy = staff.Length > 64 ? staff[..64] : staff,
            LockedAt = DateTime.UtcNow,
        });
        await ctx.SaveChangesAsync(cancel);
    }

    /// <summary>Adds an entry to a character's file and returns its number.</summary>
    public async Task<int> AddPersonalFileEntryAsync(WolfgatePersonalFileEntry entry, CancellationToken cancel = default)
    {
        if (entry.StateTime == default)
            entry.StateTime = entry.Time;

        await using var db = await GetDb(cancel);
        db.DbContext.WolfgatePersonalFileEntry.Add(entry);
        await db.DbContext.SaveChangesAsync(cancel);
        return entry.Id;
    }

    /// <summary>
    /// Keeps or drops an entry in a file of the player's own. Only an undecided one can be kept, a kept one can still be dropped,
    /// and a forged one or one of <paramref name="running"/>, the round that isn't over, isn't theirs to decide on. One whose time
    /// is over is deleted.
    /// </summary>
    public async Task<WGPersonalFileResult> DecidePersonalFileEntryAsync(Guid user, int id, bool keep, int? running, DateTime now, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var entry = await ctx.WolfgatePersonalFileEntry.SingleOrDefaultAsync(e => e.Id == id && e.Profile.Preference.UserId == user, cancel);
        if (entry == null || entry.Forged || entry.RoundId == running)
            return WGPersonalFileResult.NotFound;

        var state = (WGFileEntryState) entry.State;
        if (WGPersonalFileRules.Expired(state, NormalizeDatabaseTime(entry.Time), now))
        {
            ctx.WolfgatePersonalFileEntry.Remove(entry);
            await ctx.SaveChangesAsync(cancel);
            return WGPersonalFileResult.NotFound;
        }

        if (state != WGFileEntryState.Undecided && (keep || state != WGFileEntryState.Kept))
            return WGPersonalFileResult.NotFound;

        if (keep)
        {
            var profile = entry.ProfileId;
            const int kept = (int) WGFileEntryState.Kept;
            if (await ctx.WolfgatePersonalFileEntry.CountAsync(e => e.ProfileId == profile && e.State == kept, cancel) >= WGPersonalFileRules.MaxKept)
                return WGPersonalFileResult.Full;
        }

        entry.State = (int) (keep ? WGFileEntryState.Kept : WGFileEntryState.Dropped);
        entry.StateTime = now;
        await ctx.SaveChangesAsync(cancel);
        await DeleteGoneEntries(ctx, entry.ProfileId, now, cancel);
        return WGPersonalFileResult.Done;
    }

    /// <summary>Deletes what was dropped or removed so long ago that staff won't put it back.</summary>
    private async Task DeleteGoneEntries(ServerDbContext ctx, int profile, DateTime now, CancellationToken cancel)
    {
        const int dropped = (int) WGFileEntryState.Dropped;
        const int removed = (int) WGFileEntryState.Removed;
        var before = now - WGPersonalFileRules.KeepGone;
        try
        {
            await ctx.WolfgatePersonalFileEntry
                .Where(e => e.ProfileId == profile && (e.State == dropped || e.State == removed) && e.StateTime < before)
                .ExecuteDeleteAsync(cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _opsLog.Error($"Failed to delete old entries of the personal file of profile {profile}: {e}");
        }
    }

    /// <summary>Whether staff stopped an account from writing files.</summary>
    public async Task<bool> PersonalFilesLockedAsync(Guid user, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgatePersonalFileLock.AnyAsync(l => l.PlayerUserId == user, cancel);
    }

    /// <summary>Sets what became of an entry in a file of this player, for staff. Null when there is none with that number.</summary>
    public async Task<WolfgatePersonalFileEntry?> SetPersonalFileEntryStateAsync(Guid user, int id, WGFileEntryState state, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var entry = await db.DbContext.WolfgatePersonalFileEntry.SingleOrDefaultAsync(e => e.Id == id && e.Profile.Preference.UserId == user, cancel);
        if (entry == null)
            return null;

        entry.State = (int) state;
        entry.StateTime = DateTime.UtcNow;
        await db.DbContext.SaveChangesAsync(cancel);
        entry.Time = NormalizeDatabaseTime(entry.Time);
        return entry;
    }

    /// <summary>A player's characters with their files, one row for each and without entries.</summary>
    private static IQueryable<WGStoredPersonalFile> PersonalFiles(ServerDbContext ctx, Guid user)
    {
        return from profile in ctx.Profile.AsNoTracking()
            where profile.Preference.UserId == user
            join written in ctx.WolfgatePersonalFile on profile.Id equals written.ProfileId into files
            from file in files.DefaultIfEmpty()
            select new WGStoredPersonalFile
            {
                ProfileId = profile.Id,
                Slot = profile.Slot,
                Name = profile.CharacterName,
                File = file,
                Locked = ctx.WolfgatePersonalFileLock.Any(l => l.PlayerUserId == user),
            };
    }

    /// <summary>Reads entries, oldest first, and deletes those the player didn't decide on in time.</summary>
    private async Task<List<WolfgatePersonalFileEntry>> PersonalFileEntries(ServerDbContext ctx, IQueryable<WolfgatePersonalFileEntry> query, CancellationToken cancel)
    {
        var entries = await query.AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancel);
        foreach (var entry in entries)
        {
            entry.Time = NormalizeDatabaseTime(entry.Time);
        }

        var now = DateTime.UtcNow;
        var expired = entries.Where(e => WGPersonalFileRules.Expired((WGFileEntryState) e.State, e.Time, now)).Select(e => e.Id).ToList();
        if (expired.Count == 0)
            return entries;

        entries.RemoveAll(e => expired.Contains(e.Id));

        // The file can be read without this. What is left goes at the next reading.
        try
        {
            const int undecided = (int) WGFileEntryState.Undecided;
            await ctx.WolfgatePersonalFileEntry.Where(e => expired.Contains(e.Id) && e.State == undecided).ExecuteDeleteAsync(cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _opsLog.Error($"Failed to delete expired entries of personal files: {e}");
        }

        return entries;
    }

    /// <summary>Writes the texts over the row there is, or adds one.</summary>
    private static async Task WritePersonalFile(ServerDbContext ctx, WolfgatePersonalFile file, CancellationToken cancel)
    {
        var profile = file.ProfileId;
        if (await ctx.WolfgatePersonalFile.SingleOrDefaultAsync(f => f.ProfileId == profile, cancel) is { } old)
        {
            // What the player writes doesn't change where they were filed.
            file.FiledWith = old.FiledWith;
            ctx.Entry(old).CurrentValues.SetValues(file);
        }
        else
        {
            ctx.WolfgatePersonalFile.Add(file);
        }

        await ctx.SaveChangesAsync(cancel);
    }

    private void NormalizePersonalFile(WGStoredPersonalFile file)
    {
        if (file.File != null)
            file.File.UpdatedAt = NormalizeDatabaseTime(file.File.UpdatedAt);
    }
}
