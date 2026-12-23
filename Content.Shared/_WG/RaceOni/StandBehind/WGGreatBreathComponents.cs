using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.StandBehind;

/// <summary>Someone who can stand still for one great breath and win back a good part of their stamina.</summary>
[RegisterComponent]
public sealed partial class WGGreatBreathComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionGreatBreath";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How long the breath takes.</summary>
    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(2);

    /// <summary>Stamina it gives back.</summary>
    [DataField]
    public float Stamina = 40f;

    /// <summary>The wait from starting one breath to the next, whether or not it was finished.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(45);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/Gasp/gasp_male1.ogg", AudioParams.Default.WithVolume(4f).WithPitchScale(0.55f));

    /// <summary>When they can take the next one.</summary>
    [ViewVariables]
    public TimeSpan Ready;

    /// <summary>The breath being taken, and when it began.</summary>
    [ViewVariables]
    public DoAfterId? Breath;

    [ViewVariables]
    public TimeSpan Began;
}

/// <summary>Take a great breath.</summary>
public sealed partial class WGGreatBreathActionEvent : InstantActionEvent;

/// <summary>A great breath was finished or cut short.</summary>
[Serializable, NetSerializable]
public sealed partial class WGGreatBreathDoAfterEvent : SimpleDoAfterEvent;
