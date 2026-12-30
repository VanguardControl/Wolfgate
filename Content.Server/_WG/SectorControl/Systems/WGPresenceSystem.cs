using Content.Server.Afk;
using Content.Shared._WG.Cockpit;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Server.Player;

namespace Content.Server._WG.SectorControl.Systems;

/// <summary>
/// How long a player has done nothing, for deciding who is paid. The game's own clock (<see cref="IAfkManager"/>) hears keys,
/// clicks in the world and commands, which chat is sent as; this adds whatever they do in a window, such as aiming and
/// firing from a gunnery console. The game's clock, and what it is used for, stays as it is.
/// </summary>
public sealed partial class WGPresenceSystem : EntitySystem
{
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly Dictionary<NetUserId, TimeSpan> _windows = new();

    /// <summary>The message being handled: whose it is, and when they last used a window before it.</summary>
    private (NetUserId User, TimeSpan? Before) _latest;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BoundUserInterfaceMessageReceivedEvent>(OnMessage);
        // The cockpit's crew page asks for its list by itself for as long as it is open.
        SubscribeLocalEvent<WGCockpitCrewWatchMessage>(OnAutomaticMessage);
        _players.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatusChanged;
    }

    /// <summary>Time since the player last did anything; null when they aren't connected.</summary>
    public TimeSpan? Idle(ICommonSession session)
    {
        if (_afk.WGIdleTime(session) is not { } idle)
            return null;

        if (!_windows.TryGetValue(session.UserId, out var last))
            return idle;

        var window = _timing.RealTime - last;
        return window < idle ? window : idle;
    }

    /// <summary>Whether a player is connected and did something in the last so many seconds.</summary>
    public bool IsPresent(ICommonSession session, float seconds)
    {
        return Idle(session) is { } idle && idle.TotalSeconds < seconds;
    }

    private void OnMessage(ref BoundUserInterfaceMessageReceivedEvent args)
    {
        if (CompOrNull<ActorComponent>(args.Actor)?.PlayerSession.UserId is not { } user)
            return;

        _latest = (user, _windows.TryGetValue(user, out var before) ? before : null);
        _windows[user] = _timing.RealTime;
    }

    /// <summary>Takes back the activity that a message nobody sent was just counted as.</summary>
    private void OnAutomaticMessage(WGCockpitCrewWatchMessage args)
    {
        if (CompOrNull<ActorComponent>(args.Actor)?.PlayerSession.UserId is not { } user || user != _latest.User)
            return;

        if (_latest.Before is { } before)
            _windows[user] = before;
        else
            _windows.Remove(user);
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _windows.Remove(args.Session.UserId);
    }
}
