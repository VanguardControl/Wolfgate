using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Counters;

/// <summary>
/// The ESP disruptor grenade. Once triggered it screams for a while: psions near it are dampened,
/// it is loud for everyone, and anyone sunk is forced up.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicNoiseGrenadeComponent : Component
{
    /// <summary>How far it reaches, in tiles.</summary>
    [DataField]
    public float Radius = 6f;

    /// <summary>How long it screams.</summary>
    [DataField]
    public float Seconds = 20f;

    /// <summary>How long someone forced up out of the Undertow is stunned.</summary>
    [DataField]
    public float StunSeconds = 2f;

    /// <summary>How far each pulse of noise carries for anything listening, the Remade included.</summary>
    [DataField]
    public float NoiseRange = 15f;

    [DataField]
    public float NoiseStrength = 0.6f;

    [DataField]
    public bool Active;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse;

    /// <summary>Those it has already forced up, so each is thrown out once.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Forced = new();
}

/// <summary>Restraints that hum: whoever is cuffed with them cannot draw or use a power.</summary>
[RegisterComponent]
public sealed partial class WGPsionicDampingRestraintComponent : Component;

/// <summary>A white-noise generator. While it runs, the whole grid it stands on is too loud for the field.</summary>
[RegisterComponent]
public sealed partial class WGPsionicWhiteNoiseComponent : Component;

/// <summary>A psion dulled by a drug: they keep what they carry and draw nothing new.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicDulledComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}
