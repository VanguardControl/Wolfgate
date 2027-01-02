using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.PersonalFiles;

// For staff. Whoever calls these checks that the caller is allowed to, as the frame of the Player Panel does. Work on a player's files can
// wait for its turn, so what changes something takes "allowed" as well and asks it again right before it writes.
public sealed partial class WGPersonalFileSystem
{
    /// <summary>
    /// The files of all of a player's characters with every entry. The Private part is in them only while
    /// <see cref="WGPersonalFileCVars.StaffPrivate"/> is on; otherwise a file says no more than that it has one.
    /// </summary>
    public async Task<List<WGStaffFile>> StaffFilesAsync(NetUserId user)
    {
        var stored = await InTurn(user, () => _db.GetPlayerPersonalFilesAsync(user.UserId));
        var files = new List<WGStaffFile>();
        foreach (var row in stored)
        {
            var file = WGPersonalFileRows.FromRow(row.File);
            var hidden = !_cfg.GetCVar(WGPersonalFileCVars.StaffPrivate) && WGPersonalFileRules.TakePrivate(file, _proto);
            files.Add(new WGStaffFile(row.ProfileId, row.Slot, row.Name, file, hidden, row.Locked,
                row.Entries.Select(entry => new WGStaffFileEntry(ToEntry(entry), (WGFileEntryState) entry.State)).ToList()));
        }

        return files;
    }

    /// <summary>Whether the server lets staff read and take out a text: any but those of the Private part while that is off.</summary>
    public bool StaffMayRead(WGFileTextRef text)
    {
        return _cfg.GetCVar(WGPersonalFileCVars.StaffPrivate) || !WGPersonalFileRules.IsPrivate(text, _proto);
    }

    /// <summary>
    /// Takes one text out of a file, in the database and in every side's copy this round. False when it wasn't there, is private and staff
    /// can't read that, or isn't allowed any more.
    /// </summary>
    public async Task<bool> StaffRemoveTextAsync(NetUserId user, int profileId, WGFileTextRef text, string staff, Func<bool>? allowed = null)
    {
        var isPrivate = WGPersonalFileRules.IsPrivate(text, _proto);

        // All in one turn, or a save that comes next could write the text back.
        var removed = await InTurn<string?>(user, async () =>
        {
            var stored = (await _db.GetPlayerPersonalFilesAsync(user.UserId)).FirstOrDefault(file => file.ProfileId == profileId);
            if (allowed?.Invoke() == false || !StaffMayRead(text))
                return null;

            // During a deletion the slot is the next character's already, and what was sent for them isn't in this file.
            var slot = stored?.Slot;
            var use = slot is { } now ? SlotUse(user, now) : 0;
            var deleting = slot is { } leaving && _deleting.Contains((user, leaving));
            bool InSlot(int other) => slot != null && other == use != deleting;

            string? found = null;
            if (stored?.File != null)
            {
                var file = WGPersonalFileRows.FromRow(stored.File);
                if (TakeOut(file, text) is { } taken)
                {
                    await _db.ReplacePersonalFileAsync(WGPersonalFileRows.ToRow(profileId, file));
                    found = isPrivate ? $"{stored.Name}: a private text" : $"{stored.Name}: {taken}";
                }
            }

            // The player may just have sent the text again.
            if (slot is { } own && _waiting.TryGetValue((user, own), out var waiting) && InSlot(waiting.Use) && TakeOut(waiting.File, text) is { } sent)
                found ??= isPrivate ? "a private text" : sent;

            // The round may still have what the player has taken out of the saved file since, and its file may not know its profile yet.
            foreach (var written in _files.Values
                         .Where(file => file.User == user && (file.ProfileId == profileId || file.ProfileId == null && file.Slot == slot && InSlot(file.Use)))
                         .SelectMany(file => file.Copies.Values.Select(copy => copy.Written).Append(file.Card)))
            {
                if (written != null && TakeOut(written, text) is { } copied)
                    found ??= copied;
            }

            return found;
        });
        if (removed == null)
            return false;

        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} took a text out of a file of {Account(user):subject}, {removed}");
        return true;
    }

    /// <summary>
    /// Takes an entry out of a file, or puts one back that was taken out or dropped. The player keeps one put back, even if the
    /// file is full. False when there is no such entry, or it isn't allowed any more.
    /// </summary>
    public async Task<bool> StaffSetEntryAsync(NetUserId user, int id, bool removed, string staff, Func<bool>? allowed = null)
    {
        // In turn with the player's own decisions, or one of those under way would undo this.
        var row = await InTurn<WolfgatePersonalFileEntry?>(user, async () =>
        {
            if (allowed?.Invoke() == false)
                return null;

            var changed = await _db.SetPersonalFileEntryStateAsync(user.UserId, id, removed ? WGFileEntryState.Removed : WGFileEntryState.Kept);
            if (changed == null || _files.Values.FirstOrDefault(file => file.ProfileId == changed.ProfileId) is not { } known)
                return changed;

            var copy = Copy(known, changed.Side);
            copy.Entries.RemoveAll(entry => entry.Id == id);
            if (!removed)
            {
                copy.Entries.Add(ToEntry(changed));
                copy.Entries.Sort((one, other) => one.Time.CompareTo(other.Time));
            }

            return changed;
        });
        if (row == null)
            return false;

        var done = removed ? "took out" : "put back";
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} {done} entry {id} of a file of {Account(user):subject}, signed {row.AuthorName}: {row.Text}");
        return true;
    }

    /// <summary>
    /// Stops a player from writing files, for the characters they have and any they make later, or lets them again. What is there
    /// stays. False when it isn't allowed any more.
    /// </summary>
    public async Task<bool> StaffLockAsync(NetUserId user, bool locked, string staff, Func<bool>? allowed = null)
    {
        var changed = await InTurn(user, async () =>
        {
            if (allowed?.Invoke() == false)
                return false;

            await _db.LockPersonalFilesAsync(user.UserId, locked, staff);
            return true;
        });
        if (!changed)
            return false;

        var done = locked ? "locked" : "unlocked";
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Medium, $"{staff} {done} the personal files of {Account(user):subject}");
        return true;
    }

    /// <summary>
    /// What happened to a player's files, newest first: their own changes with the new text but for the Private part, who opened them and wrote in them, and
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
    private string? TakeOut(WGPersonalFileData file, WGFileTextRef text)
    {
        if (text.Part is { } part && file.Texts.Remove(part, out var free))
            return $"{WGFileNames.Part(part)}: {free}";

        if (text.Prompt is { } prompt && file.Answers.Remove(prompt, out var answer))
            return $"{WGFileNames.Prompt(prompt, _proto)}: {answer}";

        if (text.Fact is { } fact && file.Facts.TryGetValue(fact, out var line) && line.Statement == WGFactStatement.False)
        {
            file.State(fact, WGFactStatement.LeftOut);
            return $"{WGFileNames.Fact(fact)}: {line.Words}";
        }

        return null;
    }
}

/// <summary>A character's file as staff see it.</summary>
/// <param name="PrivateHidden">Whether there is something in the Private part that staff aren't shown.</param>
/// <param name="Locked">Whether the player can't write files, for any character.</param>
public sealed record WGStaffFile(int ProfileId, int Slot, string Name, WGPersonalFileData File, bool PrivateHidden, bool Locked, List<WGStaffFileEntry> Entries);

/// <summary>An entry with the account that wrote it, and what became of it.</summary>
public sealed record WGStaffFileEntry(WGRoundEntry Entry, WGFileEntryState State);
