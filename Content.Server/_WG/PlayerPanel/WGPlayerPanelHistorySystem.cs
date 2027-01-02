using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.PlayerPanel;

/// <summary>A note staff leave for each other about a player. It lasts for the round.</summary>
public sealed record WGPlayerPanelHandover(string Text, string By);

/// <summary>
/// What happened to each player this round, and the handover notes staff leave. Both are kept in memory and end with
/// the round.
/// </summary>
public sealed partial class WGPlayerPanelHistorySystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    /// <summary>Entries kept for each player; the oldest go first.</summary>
    public const int MaxEntries = 80;

    /// <summary>How long after a staff member's action the same one again counts as the same work.</summary>
    internal TimeSpan SameWork = TimeSpan.FromMinutes(2);

    /// <summary>When staff last did something to each player, by the clock: the round's time stands still in the lobby.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _lastWork = new();

    /// <summary>How often everybody's ship is compared with the last one. Movement itself raises nothing here.</summary>
    private static readonly TimeSpan ShipInterval = TimeSpan.FromSeconds(5);

    private readonly Dictionary<NetUserId, List<WGPlayerPanelTimelineEntry>> _timelines = new();
    private readonly Dictionary<NetUserId, WGPlayerPanelHandover> _handovers = new();
    private readonly Dictionary<NetUserId, EntityUid> _ships = new();
    private TimeSpan _shipTimer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGStaffVerbEvent>(OnStaffVerb);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _player.PlayerStatusChanged += OnPlayerStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatus;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _shipTimer += TimeSpan.FromSeconds(frameTime);
        if (_shipTimer < ShipInterval)
            return;

        _shipTimer = TimeSpan.Zero;
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } body
                || HasComp<GhostComponent>(body)
                || !TryComp(body, out TransformComponent? xform)
                || xform.GridUid is not { } ship
                || HasComp<MapComponent>(ship)
                || _ships.TryGetValue(session.UserId, out var last) && last == ship)
                continue;

            _ships[session.UserId] = ship;
            Add(session.UserId, WGPlayerPanelMoment.Ship, Name(ship));
        }
    }

    /// <summary>The player's round so far, oldest first.</summary>
    public IReadOnlyList<WGPlayerPanelTimelineEntry> Timeline(NetUserId user)
    {
        return _timelines.TryGetValue(user, out var entries) ? entries : Array.Empty<WGPlayerPanelTimelineEntry>();
    }

    /// <summary>Adds a line to a player's round.</summary>
    public void Add(NetUserId user, WGPlayerPanelMoment kind, string text = "")
    {
        if (!_timelines.TryGetValue(user, out var entries))
            _timelines[user] = entries = new List<WGPlayerPanelTimelineEntry>();

        var time = _ticker.RunLevel == GameRunLevel.PreRoundLobby ? TimeSpan.Zero : _ticker.RoundDuration();
        // Emptying a bag thing by thing is one line, not thirty.
        if (kind == WGPlayerPanelMoment.Staff)
        {
            if (entries.Count > 0 && entries[^1] is { Kind: WGPlayerPanelMoment.Staff } last && last.Text == text
                && _lastWork.TryGetValue(user, out var then) && _timing.RealTime - then < SameWork)
                entries.RemoveAt(entries.Count - 1);

            _lastWork[user] = _timing.RealTime;
        }

        if (entries.Count >= MaxEntries)
            entries.RemoveAt(0);

        entries.Add(new WGPlayerPanelTimelineEntry(time, kind, text));
    }

    /// <summary>The note other staff left on the player, or null.</summary>
    public WGPlayerPanelHandover? Handover(NetUserId user)
    {
        return _handovers.GetValueOrDefault(user);
    }

    /// <summary>Replaces the note on a player; an empty one takes it off.</summary>
    public void SetHandover(NetUserId user, string text, string by)
    {
        text = WGPlayerPanelIds.TrimHandover(text);
        if (text.Length == 0)
            _handovers.Remove(user);
        else
            _handovers[user] = new WGPlayerPanelHandover(text, by);
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Add(args.Session.UserId, WGPlayerPanelMoment.Joined);
        else if (args.NewStatus == SessionStatus.Disconnected && args.OldStatus == SessionStatus.InGame)
            Add(args.Session.UserId, WGPlayerPanelMoment.Left);
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        Add(args.Player.UserId, WGPlayerPanelMoment.Spawned, Name(args.Mob));
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        var died = args.NewMobState == MobState.Dead;
        if (!died && args.OldMobState != MobState.Dead || !_panels.TryGetAccount(args.Target, out var user))
            return;

        Add(user, died ? WGPlayerPanelMoment.Died : WGPlayerPanelMoment.Revived);
    }

    /// <summary>A staff verb from the right-click menu; what is done in the panel adds itself.</summary>
    private void OnStaffVerb(WGStaffVerbEvent args)
    {
        if (!_admin.HasAdminFlag(args.Staff, AdminFlags.Admin)
            || !_panels.TryGetAccount(args.Target, out var user)
            || user == args.Staff.UserId)
            return;

        Add(user, WGPlayerPanelMoment.Staff, Loc.GetString("wg-player-panel-moment-staff",
            ("staff", args.Staff.Name), ("action", WGStaffVerbs.NameOf(args.Verb))));
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _timelines.Clear();
        _lastWork.Clear();
        _handovers.Clear();
        _ships.Clear();
    }
}
