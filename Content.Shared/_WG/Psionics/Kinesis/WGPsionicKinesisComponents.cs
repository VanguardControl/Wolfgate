using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Kinesis;

/// <summary>A psion holding a loose object at their cursor with Grip.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicGripperComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public EntityUid? Held;

    /// <summary>Where the psion's cursor is, as their client last said. Server only.</summary>
    [ViewVariables]
    public MapCoordinates? Cursor;

    /// <summary>How far from the psion the object can be held.</summary>
    [DataField]
    public float Range = 6f;

    [DataField]
    public float MaxSpeed = 12f;

    /// <summary>How hard the object is pulled towards the cursor.</summary>
    [DataField]
    public float Gain = 8f;

    /// <summary>Let go while moving at least this fast, it is thrown.</summary>
    [DataField]
    public float ThrowThreshold = 4f;

    /// <summary>What it does to whoever it hits when thrown: a base, more for its mass, and a ceiling.</summary>
    [DataField]
    public float ImpactBase = 2f;

    [DataField]
    public float ImpactPerRoot = 3f;

    [DataField]
    public float ImpactMax = 30f;
}

/// <summary>Held at a psion's cursor by Grip.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicGrippedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Psion;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;
}

/// <summary>Lift: held off the floor, helpless, until the psion lets them down.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicLiftedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Psion;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>How far above the floor they hang, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Height = 0.35f;
}

/// <summary>Crush: pinned flat under the weight of the deep. The edges of their screen go dark.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPsionicCrushedComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField]
    public EntityUid? Psion;

    /// <summary>The psion's colour. Server only: others are shown each second as it lands.</summary>
    [DataField]
    public Color Colour = Color.White;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Started;

    /// <summary>When it is at its heaviest; the dark at the edges grows until then.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextBeat;

    /// <summary>Seconds it has lasted so far.</summary>
    [DataField]
    public int Beats;

    /// <summary>Blunt damage on the first second.</summary>
    [DataField]
    public float Start = 3f;

    /// <summary>What each further second adds.</summary>
    [DataField]
    public float Step = 1f;

    [DataField]
    public float Max = 10f;
}

/// <summary>The client's cursor while its psion grips something.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicGripCursorEvent : EntityEventArgs
{
    public NetCoordinates Cursor;
}

/// <summary>The psion lets go of what they grip; flung if it is moving fast.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicGripReleaseEvent : EntityEventArgs;
