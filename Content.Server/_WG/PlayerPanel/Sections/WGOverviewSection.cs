using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.AHelpTickets;
using Content.Server.Administration.Notes;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Shared._NF.Bank;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel.Sections;

/// <summary>The first tab: what is wrong, then the account and the character at a glance, and the two full heals.</summary>
public sealed partial class WGOverviewSection : WGPlayerPanelSection
{
    [Dependency] private IAdminNotesManager _notes = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private AdminSystem _admin = default!;
    [Dependency] private AHelpTicketSystem _tickets = default!;
    [Dependency] private RejuvenateSystem _rejuvenate = default!;
    [Dependency] private WGPlayerPanelHistorySystem _history = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    public const string Rejuvenate = "Rejuvenate";

    /// <summary>How old a note may be to count as recent.</summary>
    private static readonly TimeSpan RecentNote = TimeSpan.FromDays(14);

    public override string Id => WGPlayerPanelIds.Overview;
    public override LocId Name => "wg-player-panel-section-overview";
    public override string Icon => "user";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 100;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(Rejuvenate, "wg-player-panel-rejuvenate", AdminFlags.Debug) { Works = WGPlayerPanelWorks.Round, Impact = LogImpact.High },
    };

    /// <summary>What the database says about the account. A figure is null when the viewer's flags don't cover it.</summary>
    private sealed record Account(TimeSpan Playtime, int? Notes, int? RecentNotes, int? Bans, int? RunningBans, int? RunningRoleBans, int Shared);

    public override async Task<object?> Load(WGPlayerPanelRequest request)
    {
        var user = request.Subject.User;
        var playtimes = _db.GetPlayTimes(user);
        var known = _db.GetPlayerRecordByUserId(user);
        var remarks = _notes.CanView(request.Viewer) ? _notes.GetAllAdminRemarks(user) : null;
        var seesBans = request.Has(AdminFlags.Ban);
        var bans = seesBans ? _db.GetServerBansAsync(null, user, null, null) : null;
        var roleBans = seesBans ? _db.GetServerRoleBansAsync(null, user, null, null, false) : null;

        var notes = remarks == null ? null : (await remarks).OfType<AdminNoteRecord>().ToList();
        var allBans = bans == null ? null : await bans;
        var now = DateTimeOffset.UtcNow;

        // Only the count goes to the client, never an address.
        var address = _player.TryGetSessionById(user, out var session)
            ? session.Channel.RemoteEndPoint.Address
            : (await known)?.LastSeenAddress;
        var shared = address == null
            ? 0
            : _player.Sessions.Count(other => other.UserId != user && other.Channel.RemoteEndPoint.Address.Equals(address));

        return new Account(
            (await playtimes).FirstOrDefault(time => time.Tracker == PlayTimeTrackingShared.TrackerOverall)?.TimeSpent ?? TimeSpan.Zero,
            notes?.Count,
            notes?.Count(note => now - note.CreatedAt < RecentNote),
            allBans?.Count,
            allBans?.Count(ban => ban.Unban == null && (ban.ExpirationTime == null || ban.ExpirationTime > now)),
            // Banning somebody from a department makes one ban for each of its roles, all with the same time.
            roleBans == null ? null : (await roleBans).DistinctBy(ban => ban.BanTime).Count(),
            shared);
    }

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        var subject = request.Subject;
        var account = loaded as Account;
        var data = new WGPlayerPanelOverviewData();
        AddProblems(data.Problems, subject, account);

        Add(data.Account, "wg-player-panel-line-username", subject.Username);
        Add(data.Account, "wg-player-panel-line-connection", Loc.GetString(subject.Session != null ? "wg-player-panel-online" : "wg-player-panel-offline"));
        if (account != null)
        {
            Add(data.Account, "wg-player-panel-line-playtime", Loc.GetString("wg-player-panel-hours", ("hours", (int) account.Playtime.TotalHours)));
            Add(data.Account, "wg-player-panel-line-notes", account.Notes?.ToString());
            Add(data.Account, "wg-player-panel-line-bans", account.Bans?.ToString());
            Add(data.Account, "wg-player-panel-line-shared", account.Shared.ToString());
        }

        if (subject.Body is not { } body)
            return data;

        Add(data.Character, "wg-player-panel-line-name", _entMan.GetComponent<MetaDataComponent>(body).EntityName);
        if (_entMan.TryGetComponent(body, out HumanoidAppearanceComponent? humanoid) && _proto.TryIndex(humanoid.Species, out var species))
            Add(data.Character, "wg-player-panel-line-species", Loc.GetString(species.Name));

        Add(data.Character, "wg-player-panel-line-job", _panels.JobOf(subject));
        Add(data.Character, "wg-player-panel-line-company", _panels.CompanyOf(subject).Name);
        Add(data.Character, "wg-player-panel-line-aboard", _panels.ShipOf(body));
        Add(data.Character, "wg-player-panel-line-state", Loc.GetString(StateKey(_panels.StateOf(subject))));

        var info = _admin.GetCachedPlayerInfo(subject.User);
        if (info is { Balance: not int.MinValue })
            Add(data.Character, "wg-player-panel-line-balance", BankSystemExtensions.ToSpesoString(info.Balance));

        if (info is { Antag: true })
            Add(data.Character, "wg-player-panel-line-antagonist", Loc.GetString(info.RoleProto.Name));

        return data;
    }

    private void AddProblems(List<WGPlayerPanelProblem> problems, WGPlayerPanelSubject subject, Account? account)
    {
        var state = _panels.StateOf(subject);
        if (subject.Body is { } body && state is WGPlayerPanelState.Hurt or WGPlayerPanelState.Critical or WGPlayerPanelState.Dead)
        {
            problems.Add(new WGPlayerPanelProblem("heart-pulse",
                _entMan.TryGetComponent(body, out WolfmedConsciousnessComponent? wolfmed) && state != WGPlayerPanelState.Dead
                    ? Loc.GetString("wg-player-panel-problem-condition",
                        ("condition", Loc.GetString($"wg-player-panel-condition-{wolfmed.Reading.Condition.ToString().ToLowerInvariant()}")),
                        ("blood", (int) MathF.Round(wolfmed.BloodFraction * 100f)))
                    : Loc.GetString("wg-player-panel-problem-state", ("state", Loc.GetString(StateKey(state)))),
                "Medical"));
        }

        if (_tickets.GetOpenTicket(subject.User) is { } ticket)
            problems.Add(new WGPlayerPanelProblem("comment", Loc.GetString("wg-player-panel-problem-ticket", ("number", ticket.Number)), Ticket: true));

        if (_history.Handover(subject.User) is { } handover)
            problems.Add(new WGPlayerPanelProblem("note-sticky", Loc.GetString("wg-player-panel-problem-handover", ("by", handover.By), ("text", handover.Text)), WGPlayerPanelIds.Record));

        if (account?.RunningBans > 0)
            problems.Add(new WGPlayerPanelProblem("gavel", Loc.GetString("wg-player-panel-problem-bans", ("count", account.RunningBans.Value)), WGPlayerPanelIds.Record));

        if (account?.RunningRoleBans > 0)
            problems.Add(new WGPlayerPanelProblem("gavel", Loc.GetString("wg-player-panel-problem-role-bans", ("count", account.RunningRoleBans.Value)), WGPlayerPanelIds.Record));

        if (account?.RecentNotes > 0)
            problems.Add(new WGPlayerPanelProblem("clipboard", Loc.GetString("wg-player-panel-problem-notes", ("count", account.RecentNotes.Value)), WGPlayerPanelIds.Record));

        if (subject.Session == null)
        {
            problems.Add(new WGPlayerPanelProblem("plug-circle-xmark", Loc.GetString(subject.Body != null
                ? "wg-player-panel-problem-left-body"
                : "wg-player-panel-problem-left")));
        }
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        if (action != Rejuvenate)
            return base.Run(request, action, args);

        _rejuvenate.PerformRejuvenate(request.Body);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-result-rejuvenated", ("player", request.Subject.Username)));
    }

    /// <summary>The words for a state.</summary>
    public static string StateKey(WGPlayerPanelState state)
    {
        return $"wg-player-panel-state-{state.ToString().ToLowerInvariant()}";
    }

    private static void Add(List<WGPlayerPanelLine> lines, LocId name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
            lines.Add(new WGPlayerPanelLine(name, value));
    }
}
