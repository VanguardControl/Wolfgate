using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.PersonalFiles;
using Content.Shared._WG.PersonalFiles;
using Robust.Shared.Prototypes;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>
    /// The file of the character in a slot with the entries that are kept or still to decide on, or null when no character is
    /// saved there. Entries whose time to decide is over are deleted.
    /// </summary>
    Task<WGStoredPersonalFile?> GetPersonalFileAsync(Guid user, int slot, CancellationToken cancel = default);

    /// <summary>The files of all of a player's characters with every entry, for staff.</summary>
    Task<List<WGStoredPersonalFile>> GetPlayerPersonalFilesAsync(Guid user, CancellationToken cancel = default);

    /// <summary>Saves what a player wrote for a character, unless staff don't let them.</summary>
    Task<WGPersonalFileResult> SavePersonalFileAsync(Guid user, WolfgatePersonalFile file, CancellationToken cancel = default);

    /// <summary>Replaces the texts of a file for staff, whether or not the player is locked.</summary>
    Task ReplacePersonalFileAsync(WolfgatePersonalFile file, CancellationToken cancel = default);

    /// <summary>Notes that a character is filed with a side, which keeps its copy from then on.</summary>
    Task AddPersonalFileSideAsync(int profile, ProtoId<WGFileSidePrototype> side, CancellationToken cancel = default);

    /// <summary>Stops an account from writing files for any character it has or makes, or lets it again.</summary>
    Task LockPersonalFilesAsync(Guid user, bool locked, string staff, CancellationToken cancel = default);

    /// <summary>Whether staff stopped an account from writing files.</summary>
    Task<bool> PersonalFilesLockedAsync(Guid user, CancellationToken cancel = default);

    /// <summary>Adds an entry to a character's file and returns its number.</summary>
    Task<int> AddPersonalFileEntryAsync(WolfgatePersonalFileEntry entry, CancellationToken cancel = default);

    /// <summary>Keeps or drops an entry in a file of the player's own. See the base for what can't be decided on.</summary>
    Task<WGPersonalFileResult> DecidePersonalFileEntryAsync(Guid user, int id, bool keep, int? running, DateTime now, CancellationToken cancel = default);

    /// <summary>Sets what became of an entry in a file of this player, for staff. Null when there is none with that number.</summary>
    Task<WolfgatePersonalFileEntry?> SetPersonalFileEntryStateAsync(Guid user, int id, WGFileEntryState state, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<WGStoredPersonalFile?> GetPersonalFileAsync(Guid user, int slot, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPersonalFileAsync(user, slot, cancel));
    }

    public Task<List<WGStoredPersonalFile>> GetPlayerPersonalFilesAsync(Guid user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerPersonalFilesAsync(user, cancel));
    }

    public Task<WGPersonalFileResult> SavePersonalFileAsync(Guid user, WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SavePersonalFileAsync(user, file, cancel));
    }

    public Task ReplacePersonalFileAsync(WolfgatePersonalFile file, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ReplacePersonalFileAsync(file, cancel));
    }

    public Task AddPersonalFileSideAsync(int profile, ProtoId<WGFileSidePrototype> side, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddPersonalFileSideAsync(profile, side, cancel));
    }

    public Task LockPersonalFilesAsync(Guid user, bool locked, string staff, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.LockPersonalFilesAsync(user, locked, staff, cancel));
    }

    public Task<bool> PersonalFilesLockedAsync(Guid user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.PersonalFilesLockedAsync(user, cancel));
    }

    public Task<int> AddPersonalFileEntryAsync(WolfgatePersonalFileEntry entry, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddPersonalFileEntryAsync(entry, cancel));
    }

    public Task<WGPersonalFileResult> DecidePersonalFileEntryAsync(Guid user, int id, bool keep, int? running, DateTime now, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DecidePersonalFileEntryAsync(user, id, keep, running, now, cancel));
    }

    public Task<WolfgatePersonalFileEntry?> SetPersonalFileEntryStateAsync(Guid user, int id, WGFileEntryState state, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetPersonalFileEntryStateAsync(user, id, state, cancel));
    }
}
