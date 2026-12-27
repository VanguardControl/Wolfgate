using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.PersonalFiles;
using Content.Shared._WG.PersonalFiles;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Personal files, and what others wrote in them.
public abstract partial class ServerDbBase
{
    /// <summary>
    /// The file of the character in a slot with the entries that are kept or still to decide on, or null when no character is
    /// saved there. One query, as every arrival in the round runs it.
    /// </summary>
    public async Task<WGStoredPersonalFile?> GetPersonalFileAsync(Guid user, int slot, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var found = await PersonalFiles(ctx, ctx.Profile.Where(p => p.Preference.UserId == user && p.Slot == slot), false)
            .SingleOrDefaultAsync(cancel);
        return found == null ? null : NormalizePersonalFile(found);
    }

    /// <summary>The files of all of a player's characters with every entry, for staff.</summary>
    public async Task<List<WGStoredPersonalFile>> GetPlayerPersonalFilesAsync(Guid user, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var found = await PersonalFiles(ctx, ctx.Profile.Where(p => p.Preference.UserId == user), true).ToListAsync(cancel);
        return found.Select(NormalizePersonalFile).OrderBy(file => file.Slot).ToList();
    }

    /// <summary>Saves what a player wrote for a character, unless staff locked any of their files.</summary>
    public async Task<WGPersonalFileResult> SavePersonalFileAsync(Guid user, WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var profile = file.ProfileId;
        if (!await ctx.Profile.AnyAsync(p => p.Id == profile && p.Preference.UserId == user, cancel))
            return WGPersonalFileResult.NotFound;

        if (await ctx.WolfgatePersonalFile.AnyAsync(f => f.Locked && f.Profile.Preference.UserId == user, cancel))
            return WGPersonalFileResult.Locked;

        await WritePersonalFile(ctx, file, cancel);
        return WGPersonalFileResult.Done;
    }

    /// <summary>Replaces the texts of a file for staff, whether or not it is locked.</summary>
    public async Task ReplacePersonalFileAsync(WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await WritePersonalFile(db.DbContext, file, cancel);
    }

    /// <summary>Locks or unlocks the files of all of a player's characters.</summary>
    public async Task LockPersonalFilesAsync(Guid user, bool locked, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var profiles = await ctx.Profile.Where(p => p.Preference.UserId == user).Select(p => p.Id).ToListAsync(cancel);
        var files = await ctx.WolfgatePersonalFile.Where(f => profiles.Contains(f.ProfileId)).ToListAsync(cancel);
        foreach (var file in files)
        {
            file.Locked = locked;
        }

        if (locked)
        {
            foreach (var profile in profiles.Except(files.Select(f => f.ProfileId)))
            {
                var empty = WGPersonalFileRows.ToRow(profile, new WGPersonalFileData());
                empty.Locked = true;
                ctx.WolfgatePersonalFile.Add(empty);
            }
        }

        await ctx.SaveChangesAsync(cancel);
    }

    /// <summary>Adds an entry to a character's file and returns its number.</summary>
    public async Task<int> AddPersonalFileEntryAsync(WolfgatePersonalFileEntry entry, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        db.DbContext.WolfgatePersonalFileEntry.Add(entry);
        await db.DbContext.SaveChangesAsync(cancel);
        return entry.Id;
    }

    /// <summary>
    /// Keeps or drops an entry in a file of the player's own. Only an undecided one can be kept, a kept one can still be dropped,
    /// and a forged one or one of <paramref name="running"/>, the round that isn't over, isn't theirs to decide on.
    /// </summary>
    public async Task<WGPersonalFileResult> DecidePersonalFileEntryAsync(Guid user, int id, bool keep, int? running, DateTime now, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var entry = await ctx.WolfgatePersonalFileEntry.SingleOrDefaultAsync(e => e.Id == id && e.Profile.Preference.UserId == user, cancel);
        if (entry == null || entry.Forged || entry.RoundId == running)
            return WGPersonalFileResult.NotFound;

        var state = WGPersonalFileRules.StateAt((WGFileEntryState) entry.State, NormalizeDatabaseTime(entry.Time), now);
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
        await ctx.SaveChangesAsync(cancel);
        return WGPersonalFileResult.Done;
    }

    /// <summary>Sets what became of an entry, for staff. Null when there is none with that number.</summary>
    public async Task<WolfgatePersonalFileEntry?> SetPersonalFileEntryStateAsync(int id, WGFileEntryState state, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var entry = await db.DbContext.WolfgatePersonalFileEntry.SingleOrDefaultAsync(e => e.Id == id, cancel);
        if (entry == null)
            return null;

        entry.State = (int) state;
        await db.DbContext.SaveChangesAsync(cancel);
        return entry;
    }

    private static IQueryable<WGStoredPersonalFile> PersonalFiles(ServerDbContext ctx, IQueryable<Profile> profiles, bool all)
    {
        const int undecided = (int) WGFileEntryState.Undecided;
        const int kept = (int) WGFileEntryState.Kept;
        return from profile in profiles.AsNoTracking()
            join written in ctx.WolfgatePersonalFile.AsNoTracking() on profile.Id equals written.ProfileId into files
            from file in files.DefaultIfEmpty()
            select new WGStoredPersonalFile
            {
                ProfileId = profile.Id,
                Slot = profile.Slot,
                Name = profile.CharacterName,
                File = file,
                Locked = ctx.WolfgatePersonalFile.Any(other => other.Locked && other.Profile.PreferenceId == profile.PreferenceId),
                Entries = ctx.WolfgatePersonalFileEntry
                    .Where(entry => entry.ProfileId == profile.Id && (all || entry.State == undecided || entry.State == kept))
                    .OrderBy(entry => entry.Id)
                    .ToList(),
            };
    }

    /// <summary>Writes the texts over the row there is, or adds one. Its lock stays as it was.</summary>
    private static async Task WritePersonalFile(ServerDbContext ctx, WolfgatePersonalFile file, CancellationToken cancel)
    {
        var profile = file.ProfileId;
        if (await ctx.WolfgatePersonalFile.SingleOrDefaultAsync(f => f.ProfileId == profile, cancel) is { } old)
        {
            file.Locked = old.Locked;
            ctx.Entry(old).CurrentValues.SetValues(file);
        }
        else
        {
            ctx.WolfgatePersonalFile.Add(file);
        }

        await ctx.SaveChangesAsync(cancel);
    }

    private WGStoredPersonalFile NormalizePersonalFile(WGStoredPersonalFile file)
    {
        if (file.File != null)
            file.File.UpdatedAt = NormalizeDatabaseTime(file.File.UpdatedAt);

        foreach (var entry in file.Entries)
        {
            entry.Time = NormalizeDatabaseTime(entry.Time);
        }

        return file;
    }
}
