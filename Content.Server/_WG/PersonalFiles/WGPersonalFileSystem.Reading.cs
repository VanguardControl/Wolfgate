using System.Linq;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.Reckoning;
using Content.Server.Access.Components;
using Content.Server.Database;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Access.Components;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Roles;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

public sealed partial class WGPersonalFileSystem
{
    /// <summary>
    /// Whether somebody may read a part of a file in a side's copy. It goes by the card they present and not by who they are, so a
    /// stolen or forged one works. Nobody may read the Private part, a side without a copy has nothing to read, and ghosts and AIs
    /// are never let in.
    /// </summary>
    public bool MayRead(EntityUid reader, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        return file.Copies.ContainsKey(side) && Opens(reader, kind, side);
    }

    /// <summary>
    /// A part of a file as this reader gets it, or null if they may not read it. The opening is logged and shows to the
    /// character's player. A lie in the file is given as it is written, without a mark.
    /// </summary>
    public WGFileView? Read(EntityUid reader, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        if (!MayRead(reader, file, kind, side))
            return null;

        NoteOpening(reader, file, kind, side);
        var copy = file.Copies[side];
        var view = new WGFileView(file.Public, kind, side, new(), string.Empty, new(), Entries(copy, kind, side));
        if (copy.Written is not { } written)
            return view;

        return view with
        {
            Answers = Answers(file, written, prompt => prompt.File == kind),
            Text = written.Texts.GetValueOrDefault(kind, string.Empty),
            Facts = kind == WGFileKind.Medical ? WGPersonalFileFacts.Lines(written, file.Truths) : new(),
        };
    }

    /// <summary>Whether the card somebody presents opens a part at a side.</summary>
    private bool Opens(EntityUid reader, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        if (!_enabled || kind == WGFileKind.Private || TerminatingOrDeleted(reader) || HasComp<GhostComponent>(reader)
            || HasComp<StationAiHeldComponent>(reader) || !_proto.TryIndex(side, out var keeper))
            return false;

        return keeper.Opens(kind, _access.FindAccessTags(reader), CardJob(reader));
    }

    /// <summary>
    /// The job on the card somebody presents: by its title, else the one it was issued for, since a player can word their own
    /// title.
    /// </summary>
    private ProtoId<JobPrototype>? CardJob(EntityUid holder)
    {
        if (!_idCard.TryFindIdCard(holder, out var card))
            return null;

        return _crewManifest.GetJobFromID(card.Comp) ?? CompOrNull<PresetIdCardComponent>(card.Owner)?.JobName;
    }

    /// <summary>The name and title somebody signs with: those on the card they present, else their name.</summary>
    private (string Name, string Title) Signature(EntityUid holder)
    {
        var name = string.Empty;
        var title = string.Empty;
        if (_idCard.TryFindIdCard(holder, out var card))
        {
            name = card.Comp.FullName ?? string.Empty;
            title = card.Comp.LocalizedJobTitle ?? string.Empty;
        }

        name = WGPersonalFileRules.CleanText(name, WGPersonalFileRules.MaxSignature, false);
        title = WGPersonalFileRules.CleanText(title, WGPersonalFileRules.MaxSignature, false);
        return (name.Length > 0 ? name : Loc.GetString("wg-file-unsigned"), title);
    }

    private void NoteOpening(EntityUid reader, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        var (name, title) = Signature(reader);
        if (file.Openings.Any(opening => opening.Name == name && opening.Title == title && opening.Kind == kind && opening.Side == side))
            return;

        file.Openings.Add(new WGFileOpening(name, title, side, kind, _ticker.RoundDuration()));
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low,
            $"{ToPrettyString(reader):player} opened the {kind} file of {file.Public.Name} ({Account(file.User):subject}) at {side.Id}");
    }

    /// <summary>The answers a filter lets through, in the prompts' order. A prompt the character isn't asked is left out.</summary>
    private List<WGFileAnswer> Answers(WGRoundFile file, WGPersonalFileData written, Func<WGFilePromptPrototype, bool> wanted)
    {
        var prompts = new List<WGFilePromptPrototype>();
        foreach (var id in written.Answers.Keys)
        {
            if (_proto.TryIndex(id, out var prompt) && prompt.Asks(file.SpeciesId, file.Home) && wanted(prompt))
                prompts.Add(prompt);
        }

        return prompts.OrderBy(prompt => prompt.Order)
            .ThenBy(prompt => prompt.ID, StringComparer.Ordinal)
            .Select(prompt => new WGFileAnswer(prompt.ID, written.Answers[prompt.ID]))
            .ToList();
    }

    private List<WGFileEntryView> Entries(WGSideCopy copy, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        return copy.Entries
            .Where(entry => WGPersonalFileRules.PartOf(entry.Kind) == kind)
            .Select(entry => new WGFileEntryView(entry.Id, entry.Kind, side, entry.Text, entry.AuthorName, entry.AuthorTitle,
                Dated(side, entry.Time), WGFileEntryState.Kept))
            .ToList();
    }

    /// <summary>A date by a side's calendar.</summary>
    private DateTime Dated(ProtoId<WGFileSidePrototype> side, DateTime time)
    {
        return _proto.TryIndex(side, out var keeper) && _proto.TryIndex(keeper.Reckoning, out var reckoning)
            ? WGReckoningSystem.Date(reckoning, time)
            : time.Date;
    }

    /// <summary>An account for the admin log, which lists it among the log's players, connected or not.</summary>
    private WGLogAccount Account(NetUserId user)
    {
        return new WGLogAccount(_players.TryGetPlayerData(user, out var data) ? data.UserName : user.ToString(), user.UserId);
    }

    private static WGRoundEntry ToEntry(WolfgatePersonalFileEntry row)
    {
        return new WGRoundEntry
        {
            Id = row.Id,
            RoundId = row.RoundId,
            Kind = (WGFileEntryKind) row.Kind,
            Side = WGPersonalFileRows.Side(row.Side),
            Text = row.Text,
            AuthorName = row.AuthorName,
            AuthorTitle = row.AuthorTitle,
            Author = row.AuthorUserId is { } author ? new NetUserId(author) : null,
            Time = row.Time,
            Forged = row.Forged,
        };
    }
}
