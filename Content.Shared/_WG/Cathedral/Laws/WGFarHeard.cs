using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>Sent to a visitor shortly before the beadles' staves come down: where those are that are too far off for their client to know of.</summary>
[Serializable, NetSerializable]
public sealed class WGFarStavesEvent(long tap, List<Vector2> at) : EntityEventArgs
{
    /// <summary>Seconds from one tap to the next, everywhere.</summary>
    public const double Every = 2;

    /// <summary>Which tap it is, counted from the clock's start.</summary>
    public readonly long Tap = tap;

    /// <summary>Where on the listener's own map.</summary>
    public readonly List<Vector2> At = at;
}

/// <summary>Sent to a visitor who hears something said that nobody is seen to say.</summary>
[Serializable, NetSerializable]
public sealed class WGFarWordsEvent(NetCoordinates at, string words) : EntityEventArgs
{
    public readonly NetCoordinates At = at;
    public readonly string Words = words;
}
