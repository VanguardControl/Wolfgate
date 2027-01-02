using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Heat;

/// <summary>Heat an Esper took from something with Thermal Exchange and hasn't put anywhere yet.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicCarriedHeatComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Joules;

    /// <summary>When it goes into the Esper themselves.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;
}

/// <summary>Heat crossed from one place to another; everyone who can see it is shown.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicHeatFlowEvent(NetCoordinates from, NetCoordinates to, int joules) : EntityEventArgs
{
    public readonly NetCoordinates From = from;
    public readonly NetCoordinates To = to;
    public readonly int Joules = joules;
}
