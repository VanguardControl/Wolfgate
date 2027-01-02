using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>A psion whose voice is somewhere else for a while.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicThrownVoiceComponent : Component
{
    /// <summary>What speaks for them there.</summary>
    [DataField]
    public EntityUid Voice;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}

/// <summary>What speaks for a psion where they threw their voice. Nobody sees it.</summary>
[RegisterComponent]
public sealed partial class WGPsionicVoiceComponent : Component
{
    /// <summary>Whose voice it is.</summary>
    [DataField]
    public EntityUid Psion;
}
