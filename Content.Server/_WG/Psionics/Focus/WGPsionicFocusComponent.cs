using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Focus;

/// <summary>
/// A psion holding a power open: one that lasts only while they keep their mind on it. One focus at a time.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicFocusComponent : Component
{
    /// <summary>The power being held.</summary>
    [DataField]
    public ProtoId<WGPsionicPowerPrototype> Power;

    [DataField]
    public EntityUid? Target;

    /// <summary>It ends by itself then.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The target must stay in sight and within <see cref="Range"/>.</summary>
    [DataField]
    public bool NeedsSight;

    [DataField]
    public float Range;

    /// <summary>The psion must stay where they stood.</summary>
    [DataField]
    public bool NeedsStill;

    [DataField]
    public Vector2 At;

    [DataField]
    public EntityUid? AtParent;

    /// <summary>Holds it costs each second it is held; it ends when there are none left.</summary>
    [DataField]
    public float Drain;

    [DataField]
    public float Drained;

    /// <summary>Its button stays lit, and using it again on the same target lets go for nothing.</summary>
    [DataField]
    public bool Toggles;
}

/// <summary>Why a focus ended.</summary>
public enum WGPsionicFocusEnd : byte
{
    /// <summary>The psion let it go.</summary>
    Released,
    Timeout,
    /// <summary>The psion was hurt.</summary>
    Hurt,
    Moved,
    LostSight,
    OutOfHolds,
    /// <summary>The psion spent Holds on something else.</summary>
    Replaced,
    /// <summary>The psion was stunned, knocked out or killed.</summary>
    Incapacitated,
    TargetGone,
}

/// <summary>Raised on a psion, and broadcast, when what they were holding open ends.</summary>
[ByRefEvent]
public readonly record struct WGPsionicFocusEndedEvent(
    EntityUid Psion,
    ProtoId<WGPsionicPowerPrototype> Power,
    EntityUid? Target,
    WGPsionicFocusEnd Reason);
