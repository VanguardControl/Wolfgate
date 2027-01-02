using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>What has become of one of the things a chapel hangs on.</summary>
[Serializable, NetSerializable]
public enum WGPartState : byte
{
    Whole,

    /// <summary>Cut right through. It goes at the end of the breath, if somebody is looking.</summary>
    Through,
    Gone,
}

[Serializable, NetSerializable]
public enum WGPartVisuals : byte
{
    State,
}

/// <summary>A part has been worked through with a tool.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPartCutDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A hand has lain on a chapel's altar for a while.</summary>
[Serializable, NetSerializable]
public sealed partial class WGAltarHandDoAfterEvent : SimpleDoAfterEvent;
