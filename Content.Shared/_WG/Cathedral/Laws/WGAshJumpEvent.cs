using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>How hard the Shard's ash is shaken by something that is heard.</summary>
[Serializable, NetSerializable]
public enum WGAshJump : byte
{
    /// <summary>A tap: one puff off the ground.</summary>
    Tap,

    /// <summary>A knock or a shot: one twice as wide, that takes a while to settle.</summary>
    Knock,

    /// <summary>A chapel has lost a part: all the ash in the air drops, everywhere at once.</summary>
    Falls,
}

/// <summary>Sent to whoever hears something, so that they see it as well.</summary>
[Serializable, NetSerializable]
public sealed class WGAshJumpEvent(NetCoordinates at, WGAshJump how) : EntityEventArgs
{
    public readonly NetCoordinates At = at;
    public readonly WGAshJump How = how;
}
