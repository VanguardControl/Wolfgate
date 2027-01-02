using Content.Shared._WG.JoinQueue;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.Server._WG.JoinQueue;

public sealed partial class WGSeatSystem
{
    /// <summary>The seats and who waits for one, for staff. Null while nobody needs a seat.</summary>
    public WGSeatSnapshot? Snapshot()
    {
        if (!Running)
            return null;

        var now = _timing.CurTime;
        var waiting = new List<WGSeatWaiting>();
        foreach (var user in _book.Line)
        {
            if (!_players.TryGetSessionById(user, out var session))
                continue;

            var view = _book.ViewOf(user, now);
            waiting.Add(new WGSeatWaiting(
                user,
                session.Name,
                view.Status,
                view.Position,
                (int) _book.WaitedBy(user, now).TotalSeconds,
                view.Estimate == MsgJoinQueueUpdate.NoEstimate ? null : view.Estimate,
                view.Left is { } left ? (int) Math.Ceiling(Math.Max(0, left.TotalSeconds)) : null,
                PlaceOf(session) == WGSeatPlace.Ghost,
                _admins.IsAdmin(session)));
        }

        return new WGSeatSnapshot(Seats, Used, Offers, waiting);
    }

    /// <summary>
    /// Offers a player in line a seat ahead of the others, though all may be taken, and tells admins who did it. False if
    /// they aren't connected and in line, or have an offer already.
    /// </summary>
    public bool LetIn(NetUserId user, string actor)
    {
        if (!Running
            || !_players.TryGetSessionById(user, out var session)
            || session.Status != SessionStatus.InGame)
            return false;

        ReadRules();
        if (!_book.OfferNow(user, _timing.CurTime))
            return false;

        _chat.SendAdminAnnouncement(Loc.GetString("wg-seat-admin-offered", ("name", session.Name), ("actor", actor)));
        Tell();
        return true;
    }
}

/// <summary>The seats in the round and who waits for one. Used counts those held for someone or on offer.</summary>
public sealed record WGSeatSnapshot(int Seats, int Used, int Offers, List<WGSeatWaiting> Waiting);

/// <summary>A connected player in line for a seat.</summary>
/// <param name="EstimateSeconds">The guess at the wait; null while it isn't known.</param>
/// <param name="OfferSeconds">What is left to take the seat they are offered; null without an offer.</param>
/// <param name="Watching">Whether they watch as a ghost while they wait. The others are in the lobby.</param>
public sealed record WGSeatWaiting(
    NetUserId User,
    string Name,
    WGSeatStatus Status,
    int Position,
    int WaitedSeconds,
    int? EstimateSeconds,
    int? OfferSeconds,
    bool Watching,
    bool Admin);
