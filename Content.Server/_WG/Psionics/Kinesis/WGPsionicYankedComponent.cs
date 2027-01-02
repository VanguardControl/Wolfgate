using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>Pulled by Kinesis: brought to a stop at the psion's feet when the yank lands, even in vacuum.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicYankedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}
