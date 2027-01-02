using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>Lifted by a Slam, which brings them down by itself in a moment.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicSlammingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan At;

    [DataField]
    public float Damage;

    [DataField]
    public float Knockdown;
}
