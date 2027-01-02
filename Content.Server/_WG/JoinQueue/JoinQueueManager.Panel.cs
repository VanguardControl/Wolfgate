using Content.Shared._WG.JoinQueue;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.Server._WG.JoinQueue;

public sealed partial class JoinQueueManager
{
    /// <summary>Players who never wait, as the panel last sent them. Empty after a restart until it sends them again.</summary>
    private readonly HashSet<NetUserId> _skippers = new();

    /// <summary>Whether the panel says that a player never waits, neither here nor for a seat in the round.</summary>
    public bool Skips(NetUserId user) => _skippers.Contains(user);

    /// <summary>Replaces the players who join past the queue and the cap, and lets in those of them already waiting.</summary>
    public void SetSkippers(IEnumerable<NetUserId> users)
    {
        _skippers.Clear();
        _skippers.UnionWith(users);

        // A copy, since letting one in takes them out of the line.
        foreach (var user in new List<NetUserId>(_line.PresentUsers))
        {
            if (_skippers.Contains(user))
                Enter(user, name => Loc.GetString("join-queue-admin-admitted", ("name", name)));
        }
    }

    /// <summary>
    /// Lets a waiting player in at once, past the queue and the cap, and tells admins who did it. False if they aren't
    /// connected and waiting.
    /// </summary>
    public bool LetIn(NetUserId user, string actor)
    {
        return Enter(user, name => Loc.GetString("join-queue-admin-let-in", ("name", name), ("actor", actor)));
    }

    private bool Enter(NetUserId user, Func<string, string> announcement)
    {
        if (!_line.IsPresent(user)
            || !_players.TryGetSessionById(user, out var session)
            || session.Status != SessionStatus.Connected)
            return false;

        // No slot opened, so this stays out of the pace the wait estimate goes by.
        _line.Remove(user);
        _sawmill.Info($"{session.Name} leaves the queue past the cap");
        _chat.SendAdminAnnouncement(announcement(session.Name));
        _players.JoinGame(session);
        Changed();
        return true;
    }

    /// <summary>The queue as it stands, for staff.</summary>
    public JoinQueueSnapshot Snapshot()
    {
        var now = _timing.RealTime;
        var waiting = new List<JoinQueueWaiting>();
        foreach (var user in _line.PresentUsers)
        {
            if (!_players.TryGetSessionById(user, out var session))
                continue;

            var position = _line.PositionOf(user);
            var estimate = _line.EstimateSeconds(position, now);
            waiting.Add(new JoinQueueWaiting(
                user,
                session.Name,
                position,
                (int) _line.WaitedBy(user, now).TotalSeconds,
                estimate == MsgJoinQueueUpdate.NoEstimate ? null : estimate,
                _admins.IsAdmin(session)));
        }

        return new JoinQueueSnapshot(
            Enabled,
            ActiveCount(),
            Cap,
            _line.Count,
            _cfg.GetCVar(JoinQueueCVars.MaxSize),
            (int) Hold.TotalSeconds,
            waiting);
    }
}

/// <summary>How full the server is and who waits. Places counts those held for players who disconnected.</summary>
public sealed record JoinQueueSnapshot(
    bool Enabled,
    int Players,
    int Cap,
    int Places,
    int MaxSize,
    int HoldSeconds,
    List<JoinQueueWaiting> Waiting);

/// <summary>A connected player in the queue. The estimate is null while it isn't known.</summary>
public sealed record JoinQueueWaiting(
    NetUserId User,
    string Name,
    int Position,
    int WaitedSeconds,
    int? EstimateSeconds,
    bool Admin);
