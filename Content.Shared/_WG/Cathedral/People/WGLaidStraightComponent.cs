using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>On somebody who lies dead outdoors on the Shard and has been laid straight since, while nobody looked.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGLaidStraightComponent : Component
{
    /// <summary>How the body is turned: its head is toward the church.</summary>
    [DataField, AutoNetworkedField]
    public Angle Turned;

    /// <summary>Where they were left. Server only.</summary>
    [ViewVariables]
    public EntityCoordinates At;
}
