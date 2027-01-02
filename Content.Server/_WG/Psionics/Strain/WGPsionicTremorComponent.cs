using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>Decoherence tremor: an Esper's hands shake for a while after they use a power through noise.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicTremorComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>Nothing slips again before this.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSlip;
}
