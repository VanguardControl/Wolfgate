using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.PersonalFiles;

// For staff. Whoever calls these checks that the caller is allowed to, as the frame of the Player Panel does.
public sealed partial class WGPersonalFileSystem
{
    /// <summary>The files of all of a player's characters: every part, the Private one included, and every entry.</summary>
    public async Task<List<WGStaffFile>> StaffFilesAsync(NetUserId user)
    {
        var now = DateTime.UtcNow;
        var stored = await _db.GetPlayerPersonalFilesAsync(user.UserId);
        return stored.Select(file => new WGStaffFile(file.ProfileId, file.Slot, file.Name, WGPersonalFileRows.FromRow(file.File), file.Locked,
            file.Entries.Select(entry => new WGStaffFileEntry(ToEntry(entry),
                WGPersonalFileRules.StateAt((WGFileEntryState) entry.State, entry.Time, now))).ToList())).ToList();
    }

    /// <summary>Takes one text out of a file, in the database and in every side's copy this round. False when it wasn't there.</summary>
    public async Task<bool> StaffRemoveTextAsync(NetUserId user, int profileId, WGFileTextRef text, string staff)
    {
        var removed = await InTurn<string?>(user, async () =>
        {
            var stored = (await _db.GetPlayerPersonalFilesAsync(user.UserId)).FirstOrDefault(file => file.ProfileId == profileId);
            if (stored?.File == null)
                return null;

            var file = WGPersonalFileRows.FromRow(stored.File);
            if (TakeOut(file, text) is not { } taken)
                return null;

            await _db.ReplacePersonalFileAsync(WGPersonalFileRows.ToRow(profileId, file));
            return $"{stored.Name}: {taken}";
        });
        if (removed == null)
            return false;

        foreach (var copy in _files.Values.Where(file => file.ProfileId == profileId).SelectMany(file => file.Copies.Values))
        {
            if (copy.Written is { } written)
                TakeOut(written, text);
        }

        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} took a text out of a file of {Account(user):subject}, {removed}");
        return true;
    }

    /// <summary>
    /// Takes an entry out of a file, or puts one back that was taken out or dropped. The player keeps one put back, even if the
    /// file is full.
    /// </summary>
    public async Task<bool> StaffSetEntryAsync(int id, bool removed, string staff)
    {
        var row = await _db.SetPersonalFileEntryStateAsync(id, removed ? WGFileEntryState.Removed : WGFileEntryState.Kept);
        if (row == null)
            return false;

        if (_files.Values.FirstOrDefault(file => file.ProfileId == row.ProfileId) is { } known)
        {
            var copy = Copy(known, row.Side);
            copy.Entries.RemoveAll(entry => entry.Id == id);
            if (!removed)
            {
                copy.Entries.Add(ToEntry(row));
                copy.Entries.Sort((one, other) => one.Time.CompareTo(other.Time));
            }
        }

        var done = removed ? "took out" : "put back";
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} {done} entry {id} of the file of profile {row.ProfileId}, signed {row.AuthorName}: {row.Text}");
        return true;
    }

    /// <summary>Stops a player from writing in the files of all of their characters, or lets them again. What is there stays.</summary>
    public async Task StaffLockAsync(NetUserId user, bool locked, string staff)
    {
        await InTurn(user, async () =>
        {
            await _db.LockPersonalFilesAsync(user.UserId, locked);
            return true;
        });

        var done = locked ? "locked" : "unlocked";
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} {done} the personal files of {Account(user):subject}");
    }

    /// <summary>
    /// What happened to a player's files, newest first: their own changes with the new text, who opened them and wrote in them, and
    /// what staff did. It includes what the player did to the files of others.
    /// </summary>
    public Task<List<SharedAdminLog>> StaffHistoryAsync(NetUserId user, int most = 200)
    {
        return _adminLog.All(new LogFilter
        {
            Types = new HashSet<LogType> { LogType.WGPersonalFile },
            AnyPlayers = new[] { user.UserId },
            Limit = most,
        });
    }

    /// <summary>Takes a text out and returns what it was, or null when there was none. A fact whose words go is left out.</summary>
    private static string? TakeOut(WGPersonalFileData file, WGFileTextRef text)
    {
        if (text.Part is { } part && file.Texts.Remove(part, out var free))
            return $"{part}: {free}";

        if (text.Prompt is { } prompt && file.Answers.Remove(prompt, out var answer))
            return $"{prompt.Id}: {answer}";

        if (text.Fact is { } fact && file.Facts.TryGetValue(fact, out var line) && line.Statement == WGFactStatement.False)
        {
            file.Facts[fact] = new WGFactLine(WGFactStatement.LeftOut, string.Empty);
            return $"{fact}: {line.Words}";
        }

        return null;
    }
}

/// <summary>A character's file as staff see it.</summary>
public sealed record WGStaffFile(int ProfileId, int Slot, string Name, WGPersonalFileData File, bool Locked, List<WGStaffFileEntry> Entries);

/// <summary>An entry with the account that wrote it, and what became of it.</summary>
public sealed record WGStaffFileEntry(WGRoundEntry Entry, WGFileEntryState State);
