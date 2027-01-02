using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Stasis;

/// <summary>A severed limb or a body that a psion told to wait. It goes no further off until then.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicKeptComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Next;
}
