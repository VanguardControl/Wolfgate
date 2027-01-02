using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceThaven.OathStone;

/// <summary>How far an oath has come.</summary>
[Serializable, NetSerializable]
public enum WGOathState : byte
{
    /// <summary>Carved, and waiting for the other mark.</summary>
    Carved,

    /// <summary>Marked by both.</summary>
    Sworn,

    Kept,

    Broken,
}

[Serializable, NetSerializable]
public enum WGOathStoneVisuals : byte
{
    State,
}

/// <summary>Raised on a Thaven who has carved a promise into a rock.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCarveOathDoAfterEvent : SimpleDoAfterEvent;
