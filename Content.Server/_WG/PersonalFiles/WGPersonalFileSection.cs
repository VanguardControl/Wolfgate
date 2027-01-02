using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.PlayerPanel;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

/// <summary>
/// The Files tab of the Player Panel: every part of the files of a player's characters, with a way to take out a text or an entry,
/// stop the player from writing, and see what happened. The panel's frame checks the flags for each request.
/// </summary>
public sealed partial class WGPersonalFileSection : WGPlayerPanelSection
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGPersonalFileSystem _files = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    public const string RemoveText = "RemoveText";
    public const string RemoveEntry = "RemoveEntry";
    public const string RestoreEntry = "RestoreEntry";
    public const string Lock = "Lock";
    public const string Unlock = "Unlock";

    private const int MaxHistory = 60;

    public override string Id => "PersonalFiles";
    public override LocId Name => "wg-file-panel";
    public override string Icon => "address-card";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 950;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;
    public override bool Refreshes => false;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(RemoveText, "wg-file-panel-remove", AdminFlags.Admin) { Warning = "wg-file-panel-remove-warning" },
        new(RemoveEntry, "wg-file-panel-remove-entry", AdminFlags.Admin),
        new(RestoreEntry, "wg-file-panel-restore-entry", AdminFlags.Admin),
        new(Lock, "wg-file-panel-lock", AdminFlags.Admin),
        new(Unlock, "wg-file-panel-unlock", AdminFlags.Admin),
    };

    public override async Task<object?> Load(WGPlayerPanelRequest request)
    {
        var user = request.Subject.User;
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low, $"{request.Viewer:admin} read the personal files of {new WGLogAccount(request.Subject.Username, user.UserId):subject}");

        var files = await _files.StaffFilesAsync(user);
        var data = new WGPersonalFilePanelData { Locked = await _db.PersonalFilesLockedAsync(user.UserId) };
        var names = new Dictionary<NetUserId, string>();
        foreach (var file in files)
        {
            var entries = new List<WGPersonalFilePanelEntry>();
            foreach (var (entry, state) in file.Entries.OrderByDescending(entry => entry.Entry.Time))
            {
                entries.Add(new WGPersonalFilePanelEntry(entry.Id, entry.Kind, entry.Side, entry.Text,
                    entry.AuthorTitle.Length > 0 ? $"{entry.AuthorName}, {entry.AuthorTitle}" : entry.AuthorName,
                    await NameOf(entry.Author, names), entry.Time, state, entry.Forged));
            }

            data.Characters.Add(new WGPersonalFilePanelCharacter(file.ProfileId, file.Slot, file.Name, file.File, file.PrivateHidden, entries));
        }

        foreach (var log in await _files.StaffHistoryAsync(user, MaxHistory))
        {
            data.History.Add(new WGPlayerPanelLogEntry(log.Date, log.Message));
        }

        return data;
    }

    public override WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded)
    {
        if (loaded is not WGPersonalFilePanelData data || _cfg.GetCVar(WGPersonalFileCVars.StaffPrivate))
            return loaded as WGPersonalFilePanelData;

        // It was loaded while staff could read the Private part.
        return new WGPersonalFilePanelData
        {
            Characters = data.Characters.Select(WithoutPrivate).ToList(),
            Locked = data.Locked,
            History = data.History,
        };
    }

    /// <summary>A copy of a character without the Private part, as the loaded one is used again.</summary>
    private WGPersonalFilePanelCharacter WithoutPrivate(WGPersonalFilePanelCharacter character)
    {
        var file = character.File.Clone();
        var hidden = WGPersonalFileRules.TakePrivate(file, _proto);
        return character with { File = file, PrivateHidden = character.PrivateHidden || hidden };
    }

    public override async Task<WGPlayerPanelResult> RunAsync(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var user = request.Subject.User;
        var name = request.Subject.Username;
        var staff = request.Viewer.Name;

        // Asked again once the player's earlier work is done: rights can be taken away meanwhile.
        bool Allowed() => _panels.StillAllowed(request, this, action);
        switch (action)
        {
            case RemoveText when args is WGPersonalFileTextArgs text:
                return await _files.StaffRemoveTextAsync(user, text.ProfileId, text.Text, staff, Allowed)
                    ? Ok("wg-file-panel-removed", name)
                    : Failed(Allowed(), _files.StaffMayRead(text.Text));
            case RemoveEntry when args is WGPersonalFileEntryArgs entry:
                return await _files.StaffSetEntryAsync(user, entry.Entry, true, staff, Allowed)
                    ? Ok("wg-file-panel-entry-removed", name)
                    : Failed(Allowed());
            case RestoreEntry when args is WGPersonalFileEntryArgs entry:
                return await _files.StaffSetEntryAsync(user, entry.Entry, false, staff, Allowed)
                    ? Ok("wg-file-panel-entry-restored", name)
                    : Failed(Allowed());
            case Lock:
                return await _files.StaffLockAsync(user, true, staff, Allowed) ? Ok("wg-file-panel-locked", name) : Failed(false);
            case Unlock:
                return await _files.StaffLockAsync(user, false, staff, Allowed) ? Ok("wg-file-panel-unlocked", name) : Failed(false);
            default:
                return await base.RunAsync(request, action, args);
        }
    }

    /// <summary>Why nothing changed: the viewer isn't allowed to any more, the server hides the text from staff, or there was nothing to change.</summary>
    private static WGPlayerPanelResult Failed(bool allowed, bool readable = true)
    {
        if (!allowed)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-permission"));

        return WGPlayerPanelResult.Fail(Loc.GetString(readable ? "wg-file-panel-gone" : "wg-file-panel-private-off"));
    }

    private async Task<string> NameOf(NetUserId? author, Dictionary<NetUserId, string> known)
    {
        if (author is not { } user)
            return string.Empty;

        if (!known.TryGetValue(user, out var name))
            known[user] = name = (await _db.GetPlayerRecordByUserId(user))?.LastSeenUserName ?? user.ToString();

        return name;
    }

    private static WGPlayerPanelResult Ok(string text, string name)
    {
        return WGPlayerPanelResult.Ok(Loc.GetString(text, ("player", name)));
    }
}
