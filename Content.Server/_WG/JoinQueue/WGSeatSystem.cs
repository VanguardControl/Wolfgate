using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._WG.JoinQueue;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.JoinQueue;

/// <summary>
/// Limits how many players have a body in the round. Everyone else uses the lobby or watches as a ghost, and the first in
/// line is offered each seat that comes free. <see cref="WGSeatBook"/> holds the rules.
/// </summary>
public sealed partial class WGSeatSystem : EntitySystem
{
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(1);

    /// <summary>How often a player who waits hears where they stand when nothing changed, for the estimate.</summary>
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(10);

    /// <summary>A countdown this far off what the client was told is sent again.</summary>
    private static readonly TimeSpan Drift = TimeSpan.FromSeconds(2);

    /// <summary>Longest time between the warning about an empty seat and its end.</summary>
    private static readonly TimeSpan MaxNotice = TimeSpan.FromMinutes(1);

    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private JoinQueueManager _queue = default!;

    private readonly WGSeatBook _book = new();
    private readonly Dictionary<NetUserId, Told> _told = new();
    private TimeSpan _nextSync;
    private GameTick _countedAt;
    private int _inPlay;

    /// <summary>Whether a player needs a seat for a body right now.</summary>
    public bool Running => _queue.SeatsOn && _ticker.RunLevel == GameRunLevel.InRound;

    /// <summary>How many players may have a body at once.</summary>
    public int Seats => _queue.Seats;

    /// <summary>Seats that are taken, held for someone or on offer.</summary>
    public int Used => _book.Used;

    /// <summary>Connected players in line who would take a free seat now.</summary>
    public int ReadyInLine => Running ? _book.ReadyInLine : 0;

    /// <summary>Seats someone was offered and hasn't taken yet.</summary>
    public int Offers => _book.Offers;

    /// <summary>The connected players in line for a seat, in order, with those who let others go first.</summary>
    public IEnumerable<NetUserId> Line => _book.Line;

    /// <summary>
    /// Connected players who have a body. Use it instead of the player count for anything that grows with the crew: most of
    /// those in the lobby and the ghosts only wait or watch. Until people have spawned, go by
    /// <see cref="JoinQueueManager.ExpectedPlayers"/>.
    /// </summary>
    public int InPlay
    {
        get
        {
            if (_countedAt == _timing.CurTick)
                return _inPlay;

            _countedAt = _timing.CurTick;
            _inPlay = _players.Sessions.Count(session => session.Status == SessionStatus.InGame && PlaceOf(session) == WGSeatPlace.Body);
            return _inPlay;
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
        SubscribeLocalEvent<WGSeatWantedEvent>(OnWanted);
        SubscribeNetworkEvent<WGSeatRequestEvent>(OnRequest);
        _players.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatusChanged;
    }

    /// <summary>Where a player stands with a seat.</summary>
    public WGSeatView ViewOf(ICommonSession session) => _book.ViewOf(session.UserId, _timing.CurTime);

    /// <summary>Whether a player is in line and takes the next seat.</summary>
    public bool IsWaiting(NetUserId user) => Running && _book.IsWaiting(user);

    /// <summary>
    /// Gives a player who asks for a body a seat. False puts them in line and tells them so. Only what a player asks for
    /// goes through here: whoever gets a body some other way has a seat from then on, free or not.
    /// </summary>
    public bool TryTake(ICommonSession session)
    {
        if (!Running)
            return true;

        ReadRules();
        var given = _book.TryTake(PersonOf(session), _timing.CurTime);
        if (!given)
            TellRefused(session);

        Tell();
        return given;
    }

    /// <summary>Whether there is a seat for a player who asks for a body. It takes none, and puts nobody in line.</summary>
    public bool CanTake(ICommonSession session)
    {
        if (!Running)
            return true;

        ReadRules();
        return _book.CanTake(PersonOf(session), _timing.CurTime);
    }

    /// <summary>Offers a player a free seat, or puts them in line for one.</summary>
    public void Wait(ICommonSession session)
    {
        if (!Running)
            return;

        ReadRules();
        _book.Wait(session.UserId, _timing.CurTime);
        Tell();
    }

    /// <summary>
    /// Hands out the seats at the start of a round, and returns the ready players without one. They are in line, and are told.
    /// </summary>
    /// <param name="hosts">The host of everyone who is in a crew, since the crew needs them.</param>
    public HashSet<NetUserId> StartRound(IReadOnlyCollection<ICommonSession> ready, IReadOnlyDictionary<NetUserId, NetUserId> hosts)
    {
        if (!_queue.SeatsOn)
            return new HashSet<NetUserId>();

        ReadRules();
        var without = _book.StartRound(ready.Select(PersonOf).ToArray(), hosts, _timing.CurTime).ToHashSet();
        foreach (var session in ready)
        {
            if (without.Contains(session.UserId))
                TellRefused(session);
        }

        if (without.Count > 0)
            Log.Info($"{without.Count} of {ready.Count} ready players got no seat, with {Seats} seats");

        return without;
    }

    /// <summary>Brings the seats up to date, offers the free ones and tells everyone whose place changed.</summary>
    public void Refresh()
    {
        if (!Running)
        {
            _queue.WaitingForSeats = 0;
            foreach (var user in _told.Keys.ToArray())
            {
                if (_players.TryGetSessionById(user, out var session))
                    Send(session, new WGSeatStateEvent());
            }

            _told.Clear();
            return;
        }

        ReadRules();
        var people = _players.Sessions.Where(session => session.Status == SessionStatus.InGame).Select(PersonOf).ToArray();
        _book.Sync(people, _timing.CurTime);
        Tell();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextSync)
            return;

        _nextSync = _timing.CurTime + SyncInterval;
        Refresh();
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev) => _book.Arrive(ev.PlayerSession.UserId, _timing.CurTime);

    private void OnRestart(RoundRestartCleanupEvent ev) => _book.EndRound();

    private void OnWanted(ref WGSeatWantedEvent ev)
    {
        if (!TryTake(ev.Player))
            ev.Refused = true;
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        // The next client of theirs knows nothing yet.
        _told.Remove(args.Session.UserId);
        _book.Leave(args.Session.UserId, _timing.CurTime);
    }

    private void OnRequest(WGSeatRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!Running || session.Status != SessionStatus.InGame || PlaceOf(session) == WGSeatPlace.Body)
            return;

        switch (ev.Request)
        {
            case WGSeatRequest.Take:
                TryTake(session);
                break;
            case WGSeatRequest.Wait:
                Wait(session);
                break;
            case WGSeatRequest.Pause:
                ReadRules();
                _book.Pause(session.UserId, _timing.CurTime);
                Tell();
                break;
        }
    }

    private void ReadRules()
    {
        var empty = TimeSpan.FromMinutes(Math.Max(0f, _cfg.GetCVar(JoinQueueCVars.SeatEmptyMinutes)));
        _book.Rules = new WGSeatRules(
            _queue.Seats,
            TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(JoinQueueCVars.OfferSeconds))),
            empty,
            empty / 10 < MaxNotice ? empty / 10 : MaxNotice,
            _queue.Hold);
    }

    private WGSeatPerson PersonOf(ICommonSession session)
    {
        return new WGSeatPerson(
            session.UserId,
            PlaceOf(session),
            _cfg.GetCVar(CCVars.AdminsCountForMaxPlayers) || !_admins.IsAdmin(session),
            !_queue.Skips(session.UserId)
                && (!_cfg.GetCVar(CCVars.AdminBypassMaxPlayers) || !_admins.IsAdmin(session, includeDeAdmin: true)));
    }

    private WGSeatPlace PlaceOf(ICommonSession session)
    {
        if (session.AttachedEntity is not { } body)
            return WGSeatPlace.Lobby;

        return HasComp<GhostComponent>(body) ? WGSeatPlace.Ghost : WGSeatPlace.Body;
    }

    /// <summary>Passes on what happened to people's seats, and sends where they stand to those for whom it changed.</summary>
    private void Tell()
    {
        _queue.WaitingForSeats = _book.InLine;
        foreach (var (user, news) in _book.TakeNews())
        {
            if (_players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame)
                Tell(session, news);
        }

        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame)
                TellPlace(session);
        }
    }

    private void Tell(ICommonSession session, WGSeatNews news)
    {
        var message = news switch
        {
            WGSeatNews.Offered => Loc.GetString("wg-seat-chat-offered", ("seconds", (int) _book.Rules.Offer.TotalSeconds)),
            WGSeatNews.Missed => Loc.GetString("wg-seat-chat-missed"),
            WGSeatNews.Ending => Loc.GetString("wg-seat-chat-ending", ("seconds", (int) Math.Ceiling(_book.Rules.Notice.TotalSeconds))),
            WGSeatNews.Ended => Loc.GetString(PersonOf(session).Waits ? "wg-seat-chat-ended" : "wg-seat-chat-ended-skips"),
            _ => null,
        };
        if (message == null)
            return;

        Log.Info($"{session.Name}: seat {news}");
        _chat.DispatchServerMessage(session, message);
    }

    private void TellRefused(ICommonSession session)
    {
        _chat.DispatchServerMessage(session, Loc.GetString("wg-seat-chat-refused",
            ("position", _book.ViewOf(session.UserId, _timing.CurTime).Position),
            ("waiting", _book.Waiting)));
    }

    private void TellPlace(ICommonSession session)
    {
        var now = _timing.CurTime;
        var person = PersonOf(session);
        var state = new WGSeatStateEvent();

        // A body needs no seat panel, and whoever never waits has nothing to be told of a full round.
        var view = _book.ViewOf(session.UserId, now);
        if (person.Place != WGSeatPlace.Body && (person.Waits || view.Status is not WGSeatStatus.Out))
        {
            state.Status = view.Status;
            state.Why = view.Why;
            state.Position = view.Position;
            state.Waiting = _book.Waiting;
            state.EstimateSeconds = view.Estimate;
            state.Seats = Seats;
            state.SecondsLeft = view.Left is { } left ? (int) Math.Ceiling(Math.Max(0, left.TotalSeconds)) : WGSeatStateEvent.NoEnd;
        }

        var end = state.SecondsLeft == WGSeatStateEvent.NoEnd ? (TimeSpan?) null : now + TimeSpan.FromSeconds(state.SecondsLeft);
        if (_told.TryGetValue(session.UserId, out var told))
        {
            if (told.Says(state, end) && (state.Status is not WGSeatStatus.Waiting || now - told.At < RepeatInterval))
                return;
        }
        else if (state.Status == WGSeatStatus.None)
            return;

        _told[session.UserId] = new Told(state, end, now);
        Send(session, state);
    }

    private void Send(ICommonSession session, WGSeatStateEvent state) => RaiseNetworkEvent(state, session.Channel);

    /// <summary>The last a client was told, and when its countdown ends by that.</summary>
    private sealed record Told(WGSeatStateEvent State, TimeSpan? End, TimeSpan At)
    {
        public bool Says(WGSeatStateEvent state, TimeSpan? end)
        {
            var sameEnd = End is { } told && end is { } real ? (told - real).Duration() < Drift : End == null && end == null;
            return sameEnd
                && State.Status == state.Status
                && State.Why == state.Why
                && State.Position == state.Position
                && State.Waiting == state.Waiting
                && State.Seats == state.Seats;
        }
    }
}
