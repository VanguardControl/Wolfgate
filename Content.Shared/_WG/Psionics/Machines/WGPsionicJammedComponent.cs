using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Psionics.Machines;

/// <summary>A jammed gun: it refuses to fire until the time is up.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(WGPsionicJamSystem))]
public sealed partial class WGPsionicJammedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Flickers dead rather than jamming.</summary>
    [DataField, AutoNetworkedField]
    public bool Energy;

    /// <summary>When the next dry click may sound.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextClick;
}
