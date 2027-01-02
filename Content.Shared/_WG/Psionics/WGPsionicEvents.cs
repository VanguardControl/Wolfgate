using Content.Shared.Actions;
using Content.Shared.Alert;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics;

/// <summary>A power used on nothing but the psion.</summary>
public sealed partial class WGPsionicInstantActionEvent : InstantActionEvent
{
    [DataField(required: true)]
    public ProtoId<WGPsionicPowerPrototype> Power;
}

/// <summary>A power used on someone or something.</summary>
public sealed partial class WGPsionicEntityActionEvent : EntityTargetActionEvent
{
    [DataField(required: true)]
    public ProtoId<WGPsionicPowerPrototype> Power;
}

/// <summary>A power used on a spot.</summary>
public sealed partial class WGPsionicWorldActionEvent : WorldTargetActionEvent
{
    [DataField(required: true)]
    public ProtoId<WGPsionicPowerPrototype> Power;
}

/// <summary>A power that takes either a person or a spot.</summary>
public sealed partial class WGPsionicEntityWorldActionEvent : EntityWorldTargetActionEvent
{
    [DataField(required: true)]
    public ProtoId<WGPsionicPowerPrototype> Power;
}

/// <summary>Clicking the hex gauge toggles Be Still.</summary>
public sealed partial class WGPsionicHoldsAlertEvent : BaseAlertEvent;

/// <summary>What kind of silence a client should play.</summary>
[Serializable, NetSerializable]
public enum WGPsionicTellKind : byte
{
    Spend,
    Capstone,
    /// <summary>Global field effect.</summary>
    Presence,
}

/// <summary>
/// The tell: a hole in the sound for everyone near a power as it lands, with a ripple at the edge of the screen for
/// anyone who can't hear it.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPsionicTellEvent(NetCoordinates at, float radius, float seconds, Color colour, WGPsionicTellKind kind)
    : EntityEventArgs
{
    public readonly NetCoordinates At = at;
    public readonly float Radius = radius;
    public readonly float Seconds = seconds;
    public readonly Color Colour = colour;
    public readonly WGPsionicTellKind Kind = kind;
}

/// <summary>The pattern within the public hex. No caster, target or power identifier travels with it.</summary>
[Serializable, NetSerializable]
public enum WGShimmerShape : byte
{
    Hex,
    Hush,
    Null,
    Stasis,
    Fold,
    Echo,
    Mend,
}

/// <summary>A short shimmer in a psion's colour on whatever a power touched. Drawn by every client that sees the place.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicShimmerEvent(NetCoordinates at, Color colour, float radius, float seconds,
    WGShimmerShape shape = WGShimmerShape.Hex) : EntityEventArgs
{
    public readonly WGShimmerShape Shape = shape;
    public readonly NetCoordinates At = at;
    public readonly Color Colour = colour;
    public readonly float Radius = radius;
    public readonly float Seconds = seconds;
}

/// <summary>Private visual cue on first reaching severe resonance burn.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicBreachEvent : EntityEventArgs;

/// <summary>The psion picks their own colour from the wheel.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicSetColourEvent(Color colour) : EntityEventArgs
{
    public readonly Color Colour = colour;
}

/// <summary>
/// Marks a psion who is drawing, so the world can go faintly quieter for those close by. Present only while they
/// draw: it is the tell, and tells nothing else.
/// </summary>
[RegisterComponent, Robust.Shared.GameStates.NetworkedComponent]
public sealed partial class WGPsionicDrawingComponent : Component;
