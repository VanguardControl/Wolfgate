using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfArchive;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Content.Shared._WG.RaceSkrell.Study;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.AsfArchive;

/// <summary>
/// The ASF's archive. Anybody can file one report a round; it waits until another player from the ASF accepts it, and
/// only then goes to the database, where every later round reads it.
/// </summary>
public sealed partial class WGAsfArchiveSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private const string Company = "WGAsf";

    /// <summary>The newest kept reports, newest first.</summary>
    private readonly List<WGArchiveReport> _kept = new();
    private readonly List<WGWaitingReport> _waiting = new();

    /// <summary>The characters who filed this round, by player and the name they filed under.</summary>
    private readonly HashSet<(Guid User, string Character)> _filed = new();

    /// <summary>Reports staff removed, which a load that began before may still bring.</summary>
    private readonly HashSet<int> _removed = new();
    private int _nextWaiting;
    private bool _loaded;
    private bool _loading;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAsfArchiveComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<WGAsfArchiveComponent, GetVerbsEvent<ActivationVerb>>(OnVerbs);
        SubscribeLocalEvent<WGAsfArchiveComponent, PowerChangedEvent>(OnPower);
        Subs.BuiEvents<WGAsfArchiveComponent>(WGAsfArchiveUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<WGArchiveBrowseMessage>(OnBrowse);
            subs.Event<WGArchiveFileMessage>(OnFile);
            subs.Event<WGArchiveJudgeMessage>(OnJudge);
            subs.Event<WGArchiveLoreMessage>(OnLore);
        });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _waiting.Clear();
            _filed.Clear();
        });
    }

    private void OnInit(Entity<WGAsfArchiveComponent> ent, ref ComponentInit args)
    {
        _ui.SetUi(ent.Owner, WGAsfArchiveUiKey.Key, new InterfaceData("WGAsfArchiveBoundUserInterface"));
        if (!_loaded && !_loading)
            _ = Load();
    }

    /// <summary>Reads the newest reports. A failure is tried again when somebody next opens the records.</summary>
    private async Task Load()
    {
        _loading = true;
        try
        {
            var stored = await _db.GetArchiveReportsAsync(WGArchiveRules.Shown);
            // One accepted while this was under way may be in both.
            foreach (var row in stored)
            {
                if (!_removed.Contains(row.Id) && _kept.All(k => k.Id != row.Id))
                    _kept.Add(new WGArchiveReport(row.Id, row.Title, row.Text, row.Author, row.RoundId, row.Time));
            }

            _kept.Sort((a, b) => b.Id.CompareTo(a.Id));
            _loaded = true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load the ASF archive: {e}");
        }
        finally
        {
            _loading = false;
        }

        UpdateAll();
    }

    /// <summary>
    /// A report somebody accepted in this or an earlier round, picked at random, or null when there is none yet. The text is
    /// what a player wrote: show it as plain text.
    /// </summary>
    public WGArchiveReport? Pick() => _kept.Count == 0 ? null : _random.Pick(_kept);

    /// <summary>The start of a report on one line, cut at a word.</summary>
    public static string Excerpt(string text, int max = 120)
    {
        var line = string.Join(' ', text.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= max)
            return line;

        var cut = line.LastIndexOf(' ', max - 1);
        return line[..(cut > max / 2 ? cut : max - 1)].TrimEnd() + "…";
    }

    private void OnVerbs(Entity<WGAsfArchiveComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        // A terminal of its own opens by activating it, which brings a verb along.
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || !Powered(ent)
            || TryComp<ActivatableUIComponent>(ent, out var activatable) && activatable.Key is WGAsfArchiveUiKey)
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("wg-asf-archive-verb"),
            Act = () => _ui.OpenUi(ent.Owner, WGAsfArchiveUiKey.Key, user),
        });
    }

    private bool Powered(EntityUid uid) => !TryComp<ApcPowerReceiverComponent>(uid, out var power) || power.Powered;

    private void OnPower(Entity<WGAsfArchiveComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            _ui.CloseUi(ent.Owner, WGAsfArchiveUiKey.Key);
    }

    private void OnOpened(Entity<WGAsfArchiveComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Powered(ent))
        {
            _ui.CloseUi(ent.Owner, WGAsfArchiveUiKey.Key, args.Actor);
            return;
        }

        if (!_loaded && !_loading)
            _ = Load();
        ent.Comp.Views[args.Actor] = (0, "");
    }

    private void OnClosed(Entity<WGAsfArchiveComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Views.Remove(args.Actor);
    }

    private void OnBrowse(Entity<WGAsfArchiveComponent> ent, ref WGArchiveBrowseMessage args)
    {
        var query = args.Query is { Length: <= WGArchiveRules.MaxQuery } text ? text.Trim() : "";
        ent.Comp.Views[args.Actor] = (args.Page, query);
        Send(ent, args.Actor);
    }

    private void OnLore(Entity<WGAsfArchiveComponent> ent, ref WGArchiveLoreMessage args)
    {
        if (ent.Comp.Lore is { } lore && TryComp<ActorComponent>(args.Actor, out var actor))
            RaiseNetworkEvent(new WGOpenLoreEvent(lore.Id), actor.PlayerSession.Channel);
    }

    private void OnFile(Entity<WGAsfArchiveComponent> ent, ref WGArchiveFileMessage args)
    {
        TryFile(args.Actor, ent, args.Title, args.Text);
        Send(ent, args.Actor);
    }

    /// <summary>
    /// Files this round's report of a character, or tells them why not. The text passes what written text always passes and
    /// is logged like paper.
    /// </summary>
    public bool TryFile(EntityUid author, Entity<WGAsfArchiveComponent> desk, string title, string text)
    {
        if (!TryComp<ActorComponent>(author, out var actor))
            return false;

        if (_filed.Contains(Filing(author, actor)))
            return Refuse(author, "wg-asf-archive-filed");
        if (title.Trim().Length > WGArchiveRules.MaxTitle || text.Trim().Length > WGArchiveRules.MaxText)
            return Refuse(author, "wg-asf-archive-too-long");

        var attempt = new PaperWriteAttemptEvent(desk);
        RaiseLocalEvent(author, ref attempt);
        if (attempt.Cancelled)
            return attempt.FailReason is { } reason && Refuse(author, reason);

        title = WGChronicleRules.Clean(WGWrittenTextEvent.Apply(EntityManager, author, title), WGArchiveRules.MaxTitle, false);
        text = WGChronicleRules.Clean(WGWrittenTextEvent.Apply(EntityManager, author, text), WGArchiveRules.MaxText, true);
        if (title.Length == 0 || text.Length == 0)
            return Refuse(author, "wg-asf-archive-empty");

        var report = new WGWaitingReport
        {
            Id = --_nextWaiting,
            User = actor.PlayerSession.UserId,
            Character = Name(author),
            Title = title,
            Text = text,
            Author = WGChronicleRules.Clean(Identity.Name(author, EntityManager), WGArchiveRules.MaxName, false),
            Time = DateTime.UtcNow,
        };
        _waiting.Add(report);
        _filed.Add(Filing(author, actor));
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(author):player} filed report {report.Id} at {ToPrettyString(desk.Owner):entity} as {report.Author}, titled \"{title}\": {text}");
        _popup.PopupEntity(Loc.GetString("wg-asf-archive-filed-now"), author, author);
        UpdateAll();
        return true;
    }

    private void OnJudge(Entity<WGAsfArchiveComponent> ent, ref WGArchiveJudgeMessage args)
    {
        _ = args.Accept ? Accept(args.Actor, args.Id) : Task.FromResult(TurnDown(args.Actor, args.Id));
    }

    /// <summary>Whether a player's character may accept or turn down a report: ASF, and not the player who wrote it.</summary>
    private bool CanJudge(EntityUid user, int id, out ActorComponent judge, out WGWaitingReport report)
    {
        judge = default!;
        report = default!;
        if (!TryComp<ActorComponent>(user, out var actor) || _waiting.FirstOrDefault(w => w.Id == id) is not { Saving: false } found)
            return false;

        judge = actor;
        report = found;
        if (!IsMember(user))
            return Refuse(user, "wg-asf-archive-members");
        return found.User != actor.PlayerSession.UserId || Refuse(user, "wg-asf-archive-own");
    }

    /// <summary>Keeps a waiting report for good. It leaves the waiting list once the database has it.</summary>
    public async Task<bool> Accept(EntityUid user, int id)
    {
        if (!CanJudge(user, id, out var judge, out var report))
            return false;

        report.Saving = true;
        var who = ToPrettyString(user);
        var row = new WolfgateArchiveReport
        {
            UserId = report.User,
            Author = report.Author,
            Title = report.Title,
            Text = report.Text,
            RoundId = _ticker.RoundId,
            Time = report.Time,
            AcceptedById = judge.PlayerSession.UserId,
        };
        try
        {
            var kept = await _db.AddArchiveReportAsync(row);
            _kept.Insert(0, new WGArchiveReport(kept, row.Title, row.Text, row.Author, row.RoundId, row.Time));
            if (_kept.Count > WGArchiveRules.Shown)
                _kept.RemoveRange(WGArchiveRules.Shown, _kept.Count - WGArchiveRules.Shown);
            _waiting.Remove(report);
            _adminLog.Add(LogType.Chat, LogImpact.Low, $"{who:player} accepted report {id} of {report.Author} into the ASF archive as {kept}");
            UpdateAll();
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to keep report {id} for the ASF archive: {e}");
            report.Saving = false;
            if (!TerminatingOrDeleted(user))
                Refuse(user, "wg-asf-archive-failed");
            return false;
        }
    }

    /// <summary>Turns a waiting report down. Its author can file another.</summary>
    public bool TurnDown(EntityUid user, int id)
    {
        if (!CanJudge(user, id, out _, out var report))
            return false;

        _waiting.Remove(report);
        _filed.Remove((report.User, report.Character));
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(user):player} turned down report {id} of {report.Author}: {report.Title}");
        UpdateAll();
        return true;
    }

    /// <summary>Everything a player has filed: what waits this round and what was kept, for staff.</summary>
    public async Task<List<WGArchiveReport>> GetStaffReports(Guid user)
    {
        var waiting = _waiting.Where(w => w.User == user).Select(Show).ToList();
        var kept = await _db.GetPlayerArchiveReportsAsync(user);
        waiting.AddRange(kept.Select(r => new WGArchiveReport(r.Id, r.Title, r.Text, r.Author, r.RoundId, r.Time)));
        return waiting;
    }

    /// <summary>Takes a report out of the archive, or a waiting one, whose number is below zero, out of the round.</summary>
    public async Task<bool> Remove(int id, string admin)
    {
        if (id < 0)
        {
            if (_waiting.FirstOrDefault(w => w.Id == id) is not { Saving: false } waiting)
                return false;

            _waiting.Remove(waiting);
            _adminLog.Add(LogType.Chat, LogImpact.Medium, $"{admin} removed waiting report {id} of {waiting.Author}: {waiting.Title}: {waiting.Text}");
            UpdateAll();
            return true;
        }

        if (await _db.DeleteArchiveReportAsync(id) is not { } removed)
            return false;

        _removed.Add(id);
        _kept.RemoveAll(k => k.Id == id);
        _adminLog.Add(LogType.Chat, LogImpact.Medium, $"{admin} removed report {id} of {removed.Author} from the ASF archive: {removed.Title}: {removed.Text}");
        UpdateAll();
        return true;
    }

    private bool IsMember(EntityUid user) => TryComp<CompanyComponent>(user, out var company) && company.CompanyName == Company;

    /// <summary>A character, disguised or not.</summary>
    private (Guid, string) Filing(EntityUid author, ActorComponent actor) => (actor.PlayerSession.UserId, Name(author));

    private bool Refuse(EntityUid user, LocId why)
    {
        _popup.PopupEntity(Loc.GetString(why), user, user, PopupType.MediumCaution);
        return false;
    }

    private WGArchiveReport Show(WGWaitingReport report) =>
        new(report.Id, report.Title, report.Text, report.Author, _ticker.RoundId, report.Time);

    private void UpdateAll()
    {
        var desks = EntityQueryEnumerator<WGAsfArchiveComponent>();
        while (desks.MoveNext(out var uid, out var comp))
        {
            foreach (var viewer in comp.Views.Keys.ToArray())
                Send((uid, comp), viewer);
        }
    }

    /// <summary>
    /// Sends a viewer their page. It is a message and not the window's state, which would go to everybody who has it open.
    /// </summary>
    private void Send(Entity<WGAsfArchiveComponent> ent, EntityUid viewer)
    {
        if (!TryComp<ActorComponent>(viewer, out var actor) || !ent.Comp.Views.TryGetValue(viewer, out var view))
            return;

        _ui.ServerSendUiMessage(ent.Owner, WGAsfArchiveUiKey.Key, View(viewer, actor, view.Page, view.Query, ent.Comp.Lore != null), viewer);
    }

    private WGArchivePageMessage View(EntityUid viewer, ActorComponent actor, int page, string query, bool lore)
    {
        var found = query == ""
            ? _kept
            : _kept.Where(k => new[] { k.Title, k.Text, k.Author }.Any(t => t.Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToList();
        var pages = Math.Max(1, (found.Count + WGArchiveRules.PerPage - 1) / WGArchiveRules.PerPage);
        page = Math.Clamp(page, 0, pages - 1);
        var member = IsMember(viewer);
        var user = actor.PlayerSession.UserId;
        var own = _waiting.Where(w => w.User == user).Select(w => w.Id).ToHashSet();
        return new WGArchivePageMessage
        {
            Reports = found.Skip(page * WGArchiveRules.PerPage).Take(WGArchiveRules.PerPage).ToList(),
            Page = page,
            Pages = pages,
            Query = query,
            Waiting = _waiting.Where(w => member || w.User == user).Select(Show).ToList(),
            Own = own,
            Member = member,
            CanFile = !_filed.Contains(Filing(viewer, actor)),
            Loading = !_loaded,
            Lore = lore,
        };
    }
}
