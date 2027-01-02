using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.JoinQueue;

/// <summary>
/// Raised on the server by shared code that is about to give a player the body they asked for. When it is refused there is
/// no seat for them: they are in line for one, and have been told.
/// </summary>
[ByRefEvent]
public record struct WGSeatWantedEvent(ICommonSession Player)
{
    public bool Refused;
}

/// <summary>Where a player without a body stands with a seat in the round.</summary>
[Serializable, NetSerializable]
public enum WGSeatStatus : byte
{
    /// <summary>Nothing to wait for: a seat is free for whoever wants one.</summary>
    None,

    /// <summary>No seat is free, and they aren't in line.</summary>
    Out,

    /// <summary>In line for the next seat.</summary>
    Waiting,

    /// <summary>In line, but others go first until the player says they are ready.</summary>
    Paused,

    /// <summary>A seat is free for them, for a short while.</summary>
    Offered,

    /// <summary>They may spawn.</summary>
    Seated,
}

/// <summary>Something that happened to a player's seat.</summary>
[Serializable, NetSerializable]
public enum WGSeatNews : byte
{
    Nothing,

    /// <summary>A seat is free for them.</summary>
    Offered,

    /// <summary>They didn't take the seat in time.</summary>
    Missed,

    /// <summary>Their seat has been without a body for so long that it soon goes to someone who waits.</summary>
    Ending,

    /// <summary>Their seat went to someone who waits.</summary>
    Ended,
}

/// <summary>What a player asks for from the seat panel.</summary>
[Serializable, NetSerializable]
public enum WGSeatRequest : byte
{
    /// <summary>Take the seat on offer.</summary>
    Take,

    /// <summary>Get in line, or be ready again.</summary>
    Wait,

    /// <summary>Let others go first.</summary>
    Pause,
}

/// <summary>Tells a player in the lobby or a ghost where they stand with a seat in the round.</summary>
[Serializable, NetSerializable]
public sealed class WGSeatStateEvent : EntityEventArgs
{
    /// <summary><see cref="SecondsLeft"/> of something that has no end.</summary>
    public const int NoEnd = -1;

    public WGSeatStatus Status;

    /// <summary>Why they are in line without being ready, if it wasn't their own doing.</summary>
    public WGSeatNews Why;

    /// <summary>Their place in line, 1 being next, or the place they would have if they were ready.</summary>
    public int Position;

    /// <summary>How many wait for a seat.</summary>
    public int Waiting;

    /// <summary>The guess at the wait, or <see cref="MsgJoinQueueUpdate.NoEstimate"/>.</summary>
    public int EstimateSeconds = MsgJoinQueueUpdate.NoEstimate;

    /// <summary>How many seats there are.</summary>
    public int Seats;

    /// <summary>What is left of the offer, or of an empty seat that others wait for, or <see cref="NoEnd"/>.</summary>
    public int SecondsLeft = NoEnd;
}

/// <summary>A player pressed a button of the seat panel.</summary>
[Serializable, NetSerializable]
public sealed class WGSeatRequestEvent(WGSeatRequest request) : EntityEventArgs
{
    public readonly WGSeatRequest Request = request;
}
