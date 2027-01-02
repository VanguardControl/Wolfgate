using System.Linq;
using Content.Server._WG.AsfRescue;
using Content.Server.EUI;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfRescue;
using Content.Shared._WG.AsfWatch;
using Content.Shared._WG.RoundSetup;
using Content.Shared.ActionBlocker;
using Content.Shared.Eui;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Jobs;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AsfWatch;

/// <summary>Membership is bound at spawn and rechecked against the mind, account and company.</summary>
[RegisterComponent]
public sealed partial class WGWatchCrewComponent : Component
{
    internal EntityUid Station;
    internal EntityUid Mind;
    internal NetUserId User;
    internal int Number;
    internal string Name = "";
}

/// <summary>Gives the register its own interaction beside the normal radar interface.</summary>
public sealed partial class WGWatchSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private IGameTiming _clock = default!;

    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGAsfRescueSystem _rescue = default!;
    private readonly HashSet<WGWatchEui> _open = new();
    private TimeSpan _next;
    private TimeSpan _nextCalls;
    private const int AnswerLength = 28;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWatchTerminalComponent, GetVerbsEvent<AlternativeVerb>>(Verb);
        SubscribeLocalEvent<WGWatchTerminalComponent, BoundUIOpenedEvent>(Entered);
        SubscribeLocalEvent<WGWatchTerminalComponent, BoundUIClosedEvent>(Left);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(Spawned);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            foreach (var panel in _open.ToArray())
                panel.Close();
            _next = _nextCalls = TimeSpan.Zero;
        });
    }

    internal static bool Eligible(string? job) => job != null && WGFactionCrewPolicy.AsfJobs.Contains(job);

    private void Spawned(PlayerSpawnCompleteEvent ev)
    {
        if (Eligible(ev.JobId))
            Enrol(ev.Mob, ev.Station, ev.Player.UserId, ev.Profile.Name);
    }

    internal void Enrol(EntityUid body, EntityUid home, NetUserId user, string name)
    {
        if (!TryComp<WGWatchStationComponent>(home, out var station) ||
            !_minds.TryGetMind(body, out var mind, out _))
            return;
        var crew = EnsureComp<WGWatchCrewComponent>(body);
        crew.Mind = mind;
        crew.Station = home;
        crew.User = user;
        crew.Number = ++station.NextOfficer;
        crew.Name = name;
    }

    private bool Officer(EntityUid body, EntityUid home, out WGWatchOfficer who)
    {
        who = default;
        if (!TryComp<WGWatchCrewComponent>(body, out var crew) || crew.Station != home ||
            !TryComp<ActorComponent>(body, out var actor) || actor.PlayerSession.UserId != crew.User ||
            actor.PlayerSession.AttachedEntity != body || _mobs.IsIncapacitated(body) ||
            !TryComp<CompanyComponent>(body, out var company) || company.CompanyName != "WGAsf" ||
            !_minds.TryGetMind(body, out var mind, out _) || mind != crew.Mind ||
            !_jobs.MindTryGetJobId(mind, out var job) || !Eligible(job?.Id))
            return false;
        who = new WGWatchOfficer(crew.Number, crew.Name, job?.Id == "WGAsfEnvoy");
        return true;
    }

    internal bool Access(EntityUid desk, EntityUid body, EntityUid home, out WGWatchOfficer who)
    {
        who = default;
        return HasComp<WGWatchStationComponent>(home) && HasComp<WGWatchTerminalComponent>(desk) &&
               Transform(desk).Anchored && _stations.GetOwningStation(desk) == home &&
               TryComp<ApcPowerReceiverComponent>(desk, out var power) && power.Powered &&
               Officer(body, home, out who) && _blocker.CanInteract(body, desk) &&
               _interaction.InRangeUnobstructed(body, desk);
    }

    private void Entered(Entity<WGWatchTerminalComponent> ent, ref BoundUIOpenedEvent ev)
    {
        if (ev.UiKey is RadarConsoleUiKey or WGAsfWatchChartUiKey &&
            _stations.GetOwningStation(ent.Owner) is { } home)
            Connect(ent.Owner, ev.Actor, home);
    }

    private void Left(Entity<WGWatchTerminalComponent> ent, ref BoundUIClosedEvent ev)
    {
        var actor = ev.Actor;
        if (ev.UiKey is RadarConsoleUiKey or WGAsfWatchChartUiKey)
            foreach (var panel in _open.Where(p => p.Desk == ent.Owner && p.Player.AttachedEntity == actor).ToArray())
                panel.Close();
    }

    private void Verb(Entity<WGWatchTerminalComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (args.CanAccess && args.CanInteract && _stations.GetOwningStation(ent.Owner) is { } home
            && Access(ent.Owner, user, home, out _))
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-watch-title"),
                Act = () => Open(ent.Owner, user, home),
            });
        }
    }

    internal void Open(EntityUid desk, EntityUid body, EntityUid home)
    {
        if (!Access(desk, body, home, out _))
            return;
        var key = Screen(desk);
        if (_ui.IsUiOpen(desk, key, body))
            Connect(desk, body, home);
        else
            _ui.OpenUi(desk, key, body);
    }

    private Enum Screen(EntityUid desk) =>
        _ui.HasUi(desk, RadarConsoleUiKey.Key) ? RadarConsoleUiKey.Key : WGAsfWatchChartUiKey.Key;

    /// <summary>
    /// A lost connection or a moment's stun closes the register, and the desk under it stays open. It joins the desk
    /// again once its officer is back, so nobody has to close the desk first.
    /// </summary>
    private void Rejoin()
    {
        var desks = EntityQueryEnumerator<WGWatchTerminalComponent>();
        while (desks.MoveNext(out var desk, out _))
        {
            if (_stations.GetOwningStation(desk) is not { } home)
                continue;
            foreach (var body in _ui.GetActors(desk, Screen(desk)).ToArray())
                if (_open.All(panel => panel.Player.AttachedEntity != body))
                    Connect(desk, body, home);
        }
    }

    private void Connect(EntityUid desk, EntityUid body, EntityUid home)
    {
        if (!Access(desk, body, home, out var who))
            return;
        var player = Comp<ActorComponent>(body).PlayerSession;
        foreach (var old in _open.Where(x => x.Player == player).ToArray())
            old.Close();
        var panel = new WGWatchEui(this, home, desk, body, who.Id);
        _eui.OpenEui(panel, player);
        _open.Add(panel);
        Refresh(home);
    }

    internal void Closed(WGWatchEui panel)
    {
        _open.Remove(panel);
        Refresh(panel.Home);
    }

    internal void Refresh(EntityUid home)
    {
        foreach (var p in _open)
            if (p.Home == home)
                p.StateDirty();
    }

    private IEnumerable<WGWatchOfficer> Candidates(EntityUid home)
    {
        foreach (var panel in _open)
            if (panel.Home == home && panel.Valid(out var who) && !who.Envoy)
                yield return who;
    }

    internal WGWatchState State(WGWatchEui panel, WGWatchOfficer who)
    {
        var home = Comp<WGWatchStationComponent>(panel.Home);
        var state = home.Book.View(who, home.EnvoyPresent, panel.Selected, panel.Page, panel.CrewPage, panel.Search);
        if (who.Envoy)
            foreach (var candidate in Candidates(panel.Home))
                if (candidate.Id != home.Book.Holder?.Id)
                    state.Candidates[candidate.Id] = candidate.Name;
        panel.Selected = state.Current?.Id ?? 0;
#if DEBUG
        state.Exercise = home.Exercise;
#endif
        state.Desk = GetNetEntity(panel.Desk);
        state.Notice = panel.Notice;
        state.Calls = panel.Calls = _rescue.Calls(panel.Desk);
        state.Grants = panel.Grants = _rescue.Owed(panel.Body);
        return state;
    }

    internal void Handle(WGWatchEui panel, WGWatchOfficer who, WGWatchRequest request)
    {
        panel.Notice = "";
        if (request.Order == WGWatchOrder.Browse)
        {
            panel.Selected = request.Id;
            panel.Page = request.Page;
            panel.CrewPage = request.CrewPage;
            panel.Search = request.Text is { Length: <= 32 } ? request.Text : "";
            panel.StateDirty();
            return;
        }
        var station = Comp<WGWatchStationComponent>(panel.Home);
        CheckDuty(panel.Home, station);
        if (request.Order == WGWatchOrder.Collect)
        {
            _rescue.Collect(panel.Body);
            panel.StateDirty();
            return;
        }
        if (request.Order == WGWatchOrder.Answer)
        {
            var by = request.Text?.Trim() ?? "";
            if ((who.Envoy || station.Book.Holder?.Id == who.Id) && by.Length <= AnswerLength
                && !_rescue.Answer(request.Ship, by, panel.Body))
                panel.Notice = Loc.GetString("wg-watch-sos-gone");
            Refresh(panel.Home);
            return;
        }
        WGWatchOfficer? candidate = null;
        if (request.Order == WGWatchOrder.Offer && who.Envoy)
            candidate = Candidates(panel.Home).FirstOrDefault(x => x.Id == request.Id && x.Id > 0);
        var result = station.Book.Apply(who, request, _clock.CurTime, station.EnvoyPresent, candidate);
        if (result != null)
        {
            panel.Notice = Loc.GetString(result);
            panel.StateDirty();
            return;
        }
        if (request.Order == WGWatchOrder.File)
        {
            panel.Selected = station.Book.Trips.Values.Max(x => x.Id);
            panel.CrewPage = panel.Page = 0;
            panel.Search = "";
        }
        Refresh(panel.Home);
    }

    /// <summary>Re-evaluate the actual crew even if the Envoy hasn't opened a console.</summary>
    private void CheckDuty(EntityUid home, WGWatchStationComponent station)
    {
        var book = station.Book;
        var was = book.Revision;
        var present = false;
        var holder = false;
        var offered = false;
        var query = EntityQueryEnumerator<WGWatchCrewComponent>();
        while (query.MoveNext(out var body, out var crew))
        {
            if (crew.Station != home || !Officer(body, home, out var officer))
                continue;
            present |= officer.Envoy;
            holder |= book.Holder?.Id == officer.Id;
            offered |= book.Offered?.Id == officer.Id;
        }
        var now = _clock.CurTime;
        if (holder || book.Holder == null)
            station.LostAt = null;
        else
            station.LostAt ??= now;
        book.Maintain(now, station.LostAt is { } since && now - since >= TimeSpan.FromSeconds(30),
            !present || !offered);
        if (station.EnvoyPresent != present || was != book.Revision)
        {
            station.EnvoyPresent = present;
            Refresh(home);
        }
    }

    /// <summary>Sends the distress calls again to the desks where they changed, every few seconds as the ships drift.</summary>
    private void CheckCalls()
    {
        if (_open.Count == 0 || _clock.CurTime < _nextCalls)
            return;
        _nextCalls = _clock.CurTime + TimeSpan.FromSeconds(5);
        foreach (var panel in _open)
            if (!_rescue.Calls(panel.Desk).SequenceEqual(panel.Calls) || _rescue.Owed(panel.Body) != panel.Grants)
                panel.StateDirty();
    }

    public override void Update(float frameTime)
    {
        if (_clock.CurTime < _next)
            return;
        _next = _clock.CurTime + TimeSpan.FromSeconds(0.5);
        foreach (var panel in _open.ToArray())
            if (!panel.Valid(out _))
                panel.Close();
        Rejoin();
        CheckCalls();
        var query = EntityQueryEnumerator<WGWatchStationComponent>();
        while (query.MoveNext(out var uid, out var station))
            CheckDuty(uid, station);
    }
}

/// <summary>Selection and search belong to a single viewer. Every write repeats the access check.</summary>
internal sealed class WGWatchEui(WGWatchSystem system, EntityUid home, EntityUid desk, EntityUid body, int number)
    : BaseEui
{
    internal EntityUid Home => home;
    internal EntityUid Desk => desk;
    internal EntityUid Body => body;
    /// <summary>The distress calls and grants last sent to this viewer.</summary>
    internal List<WGDistressCall> Calls = new();
    internal int Grants;
    internal int Selected;
    internal int Page;
    internal int CrewPage;
    internal string Search = "";
    internal string Notice = "";

    internal bool Valid(out WGWatchOfficer who)
    {
        who = default;
        return Player.AttachedEntity == body && system.Access(desk, body, home, out who) && who.Id == number;
    }

    public override void Opened() => StateDirty();
    public override void Closed() => system.Closed(this);
    public override EuiStateBase GetNewState() => Valid(out var who) ? system.State(this, who) : new WGWatchState();

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGWatchRequest request)
            return;
        if (!Valid(out var who))
        {
            Close();
            return;
        }
        system.Handle(this, who, request);
    }
}
