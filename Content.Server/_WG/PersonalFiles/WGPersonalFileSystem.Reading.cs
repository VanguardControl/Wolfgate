using System.Linq;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.Reckoning;
using Content.Server.Access.Components;
using Content.Server.Database;
using Content.Shared._Mono.Company;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Access.Components;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

public sealed partial class WGPersonalFileSystem
{
    /// <summary>
    /// What a part of a file in a side's copy opens to for somebody. It goes by the card they present and not by who they are, so a
    /// stolen or forged one works. <see cref="WGFileReading.Ask"/> means that the person it is about has to be asked first, and a
    /// side without a copy has nothing to read.
    /// </summary>
    public WGFileReading Reading(EntityUid reader, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        return _enabled && file.Copies.ContainsKey(side) ? WGFileReaders.Reading(RolesOf(reader, side), kind) : WGFileReading.No;
    }

    /// <summary>
    /// A part of a file as this reader gets it, or null if they may not read it. Where the person has to be asked, it is null until
    /// <paramref name="agreed"/>. The opening is logged and shows to the character's player. A lie in the file is given as it is
    /// written, without a mark.
    /// </summary>
    public WGFileView? Read(EntityUid reader, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side, bool agreed = false)
    {
        var reading = Reading(reader, file, kind, side);
        if (reading == WGFileReading.No || reading == WGFileReading.Ask && !agreed)
            return null;

        if (HasComp<GhostComponent>(reader))
            NoteWatcher(CompOrNull<ActorComponent>(reader)?.PlayerSession, WGFileRole.Ghost, file, kind, side);
        else
            NoteOpening(reader, file, kind, side);

        return View(file, kind, side, reading);
    }

    /// <summary>
    /// A part of a file for a tool that isn't in the round, such as a mentor's, by the role its reader has there. The caller checks
    /// that they have it. It goes in the admin log, and nobody in the round learns of it.
    /// </summary>
    public WGFileView? ReadAs(ICommonSession reader, WGFileRole role, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        var reading = WGFileReaders.Reading(role, kind);
        if (!_enabled || !file.Copies.ContainsKey(side) || reading is WGFileReading.No or WGFileReading.Ask)
            return null;

        NoteWatcher(reader, role, file, kind, side);
        return View(file, kind, side, reading);
    }

    private WGFileView View(WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side, WGFileReading reading)
    {
        var copy = file.Copies[side];
        return WGFileViews.Build(file.Subject, copy.Written, kind, side, reading, Entries(copy, kind, side), _proto);
    }

    /// <summary>What somebody is to a side's files. A stranger has no role.</summary>
    private List<WGFileRole> RolesOf(EntityUid reader, ProtoId<WGFileSidePrototype> side)
    {
        var roles = new List<WGFileRole>();
        if (TerminatingOrDeleted(reader) || !_proto.TryIndex(side, out var keeper))
            return roles;

        if (HasComp<GhostComponent>(reader))
        {
            roles.Add(WGFileRole.Ghost);
            return roles;
        }

        // An AI has every door open to it, so it goes by the ship or station it is aboard. A private ship has no side.
        if (HasComp<StationAiHeldComponent>(reader))
        {
            var aboard = CompOrNull<CompanyComponent>(Transform(reader).GridUid)?.CompanyName.Id;
            if (WGFileSidePrototype.Listing(aboard, _proto)?.ID == side.Id)
                roles.Add(WGFileRole.ShipAi);

            return roles;
        }

        var tags = _access.FindAccessTags(reader);
        if (HasComp<BorgChassisComponent>(reader))
        {
            var company = CompOrNull<CompanyComponent>(reader)?.CompanyName.Id;
            if (CompOrNull<BorgSwitchableTypeComponent>(reader)?.SelectedBorgType is { } type && keeper.CyborgDoctors.Contains(type)
                && (WGFileSidePrototype.Listing(company, _proto)?.ID == side.Id || keeper.Crew.Any(tags.Contains)))
                roles.Add(WGFileRole.CyborgDoctor);

            return roles;
        }

        var job = CardJob(reader);
        roles.AddRange(keeper.RolesOf(tags, job));
        foreach (var other in _proto.EnumeratePrototypes<WGFileSidePrototype>())
        {
            if (other.Pardons && other.ID != side.Id && other.Heads.Opens(tags, job, other.Crew))
                roles.Add(WGFileRole.Pardoner);
        }

        return roles;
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
            $"{ToPrettyString(reader):player} opened the {WGFileNames.Part(kind)} file of {file.Public.Name} ({Account(file.User):subject}) at {WGFileNames.Side(side, _proto)}");
    }

    /// <summary>Logs somebody who looks from outside the round.</summary>
    private void NoteWatcher(ICommonSession? reader, WGFileRole role, WGRoundFile file, WGFileKind kind, ProtoId<WGFileSidePrototype> side)
    {
        if (reader == null || !file.Watched.Add((reader.UserId, kind)))
            return;

        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low,
            $"{reader:player} opened the {WGFileNames.Part(kind)} file of {file.Public.Name} ({Account(file.User):subject}) at {WGFileNames.Side(side, _proto)} as a {role}");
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
