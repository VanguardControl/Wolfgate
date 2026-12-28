using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

public sealed partial class WGPersonalFileSystem
{
    /// <summary>Turns at writing entries, for each account.</summary>
    private readonly WGRateWindow<NetUserId> _writing = new(WGPersonalFileRules.EntriesInWindow, WGPersonalFileRules.EntryWindow);

    /// <summary>Whether somebody may write this kind of entry at a side, which need not have a copy of the file yet.</summary>
    public bool MayWrite(EntityUid writer, WGRoundFile file, WGFileEntryKind kind, ProtoId<WGFileSidePrototype> side)
    {
        return _enabled && _cfg.GetCVar(WGPersonalFileCVars.Entries)
               && CompOrNull<ActorComponent>(writer)?.PlayerSession.UserId != file.User
               && Writes(writer, kind, side);
    }

    /// <summary>Whether somebody reads the part an entry goes in, in a role that writes.</summary>
    private bool Writes(EntityUid writer, WGFileEntryKind kind, ProtoId<WGFileSidePrototype> side)
    {
        return RolesOf(writer, side).Any(role => WGFileReaders.Writes(role)
            && WGFileReaders.Reading(role, WGPersonalFileRules.PartOf(kind)) == WGFileReading.Yes);
    }

    /// <summary>
    /// Writes in a side's copy of a file, signed with the card the writer presents, and saves it at once. It takes the access
    /// that opens the part the entry belongs in, and nobody writes in their own file.
    /// </summary>
    public WGPersonalFileResult AddEntry(EntityUid writer, WGRoundFile file, WGFileEntryKind kind, ProtoId<WGFileSidePrototype> side, string text)
    {
        if (!_enabled || !_cfg.GetCVar(WGPersonalFileCVars.Entries))
            return WGPersonalFileResult.Off;

        // A crafted message can name a kind there isn't.
        if (kind > WGFileEntryKind.Remark || _files.GetValueOrDefault(file.Number) != file)
            return WGPersonalFileResult.NotFound;

        var author = CompOrNull<ActorComponent>(writer)?.PlayerSession.UserId;
        if (author == file.User)
            return WGPersonalFileResult.OwnFile;

        if (!Writes(writer, kind, side))
            return WGPersonalFileResult.NoAccess;

        if (text.Trim().Length > WGPersonalFileRules.MaxEntryText)
            return WGPersonalFileResult.TooLong;

        text = WGPersonalFileRules.CleanText(text, WGPersonalFileRules.MaxEntryText, true);
        if (text.Length == 0)
            return WGPersonalFileResult.Empty;

        var written = file.Copies.Values.SelectMany(copy => copy.Entries).Where(entry => entry.RoundId == _ticker.RoundId).ToList();
        if (written.Count >= WGPersonalFileRules.MaxEntriesInRound
            || author != null && written.Count(entry => entry.Author == author) >= WGPersonalFileRules.MaxEntriesFromAuthor)
            return WGPersonalFileResult.Full;

        if (author is { } account && !_writing.TryTake(account, _timing.RealTime))
            return WGPersonalFileResult.TooFast;

        var (name, title) = Signature(writer);
        AddEntry(file, new WGRoundEntry
        {
            RoundId = _ticker.RoundId,
            Kind = kind,
            Side = side,
            Text = text,
            AuthorName = name,
            AuthorTitle = title,
            Author = author,
            Time = DateTime.UtcNow,
        });
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low,
            $"{ToPrettyString(writer):player} wrote in the file of {file.Public.Name} ({Account(file.User):subject}) at {WGFileNames.Side(side, _proto)}, {WGFileNames.Entry(kind)}, signed {name}, {title}: {text}");
        return WGPersonalFileResult.Done;
    }

    /// <summary>
    /// Puts an entry in a side's copy and saves it at once, without asking who may. For the game's own entries and forged ones;
    /// anybody else goes through <see cref="AddEntry(EntityUid, WGRoundFile, WGFileEntryKind, ProtoId{WGFileSidePrototype}, string)"/>.
    /// </summary>
    public void AddEntry(WGRoundFile file, WGRoundEntry entry)
    {
        Copy(file, entry.Side).Entries.Add(entry);
        _ = Save(file, entry);
    }

    /// <summary>
    /// Keeps an entry in one of the player's files or drops it. Not one of the round that is still running, or they could take a
    /// charge out while it matters.
    /// </summary>
    public async Task<WGPersonalFileResult> DecideAsync(NetUserId user, int id, bool keep)
    {
        if (!_enabled)
            return WGPersonalFileResult.Off;

        // One at a time, so that nobody gets past the most a file keeps.
        var result = await InTurn(user, () => _db.DecidePersonalFileEntryAsync(user.UserId, id, keep, RunningRound(), DateTime.UtcNow));
        if (result == WGPersonalFileResult.Done)
        {
            var done = keep ? "kept" : "dropped";
            _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low, $"{Account(user):player} {done} entry {id} in their file");
        }

        return result;
    }

    /// <summary>The round whose entries can't be decided on yet, or null between rounds.</summary>
    private int? RunningRound()
    {
        return _ticker.RunLevel == GameRunLevel.InRound ? _ticker.RoundId : null;
    }

    /// <summary>Saves what failed to be saved before, or was written before the file was loaded.</summary>
    private void SaveUnsaved()
    {
        foreach (var file in _files.Values)
        {
            SaveUnsaved(file);
        }
    }

    private void SaveUnsaved(WGRoundFile file)
    {
        foreach (var entry in file.Copies.Values.SelectMany(copy => copy.Entries).Where(entry => entry is { Id: 0, Saving: false }).ToArray())
        {
            _ = Save(file, entry);
        }
    }

    /// <summary>
    /// Writes an entry to the database. One in the file of a character that isn't saved lives as long as the round, and one that
    /// fails is tried again at the round's end.
    /// </summary>
    private async Task Save(WGRoundFile file, WGRoundEntry entry)
    {
        if (!file.Loaded || file.Slot is not { } slot)
            return;

        entry.Saving = true;
        try
        {
            // A new character may have arrived before their first save was done.
            if (file.ProfileId == null)
            {
                var profiles = await _db.GetProfileIdsAsync(file.User.UserId);
                if (!profiles.TryGetValue(slot, out var saved))
                    return;

                file.ProfileId = saved;
            }

            entry.Id = await _db.AddPersonalFileEntryAsync(new WolfgatePersonalFileEntry
            {
                ProfileId = file.ProfileId.Value,
                RoundId = entry.RoundId,
                Kind = (int) entry.Kind,
                Side = entry.Side,
                Text = entry.Text,
                AuthorName = entry.AuthorName,
                AuthorTitle = entry.AuthorTitle,
                AuthorUserId = entry.Author?.UserId,
                Time = entry.Time,
                State = (int) WGFileEntryState.Undecided,
                Forged = entry.Forged,
            });
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save an entry in the personal file of {file.User}, slot {slot}: {e}");
        }
        finally
        {
            entry.Saving = false;
        }
    }
}
