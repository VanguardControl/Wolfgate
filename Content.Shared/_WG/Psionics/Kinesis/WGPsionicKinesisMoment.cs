using Content.Shared.Hands.Components;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Kinesis;

/// <summary>The moments of the Kinesis powers that can be seen and heard on a body.</summary>
[Serializable, NetSerializable]
public enum WGPsionicKinesisMoment : byte
{
    Grip,
    GripEnd,
    Manifest,
    /// <summary>A projection turned into another form: looks like a new one, without the sound.</summary>
    Reshape,
    Pull,
    Wrest,
    Lift,
    LiftEnd,
    Slam,
    Throw,
    /// <summary>A second of the Crush begins. The step says how many went before it.</summary>
    Crush,
    /// <summary>The last beat of a Crush that ran its full time: felt, with no further second after it.</summary>
    CrushLast,
    CrushEnd,
}

/// <summary>
/// Shows one moment of a Kinesis power on a body, to everyone who can see it. It carries the psion's colour and never
/// says who the psion is.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPsionicKinesisMomentEvent(NetEntity on, WGPsionicKinesisMoment moment, Color colour) : EntityEventArgs
{
    public readonly NetEntity On = on;
    public readonly WGPsionicKinesisMoment Moment = moment;
    public readonly Color Colour = colour;

    /// <summary>The way the body or the weapon goes, in world space.</summary>
    public Angle Way;

    /// <summary>Which hand it happens at, for the powers that touch one.</summary>
    public HandLocation Hand = HandLocation.Middle;

    /// <summary>Seconds of the Crush so far.</summary>
    public byte Step;

    /// <summary>Seen but not heard, so one cast on several people makes one sound.</summary>
    public bool Quiet;
}
