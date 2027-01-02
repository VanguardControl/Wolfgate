using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Someone cut off from every channel for a while: their radios, their PDA's messages and any comms console they
/// touch send and receive nothing.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicSeveredComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>When they can next be told that the headset only hisses.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextHiss;
}
