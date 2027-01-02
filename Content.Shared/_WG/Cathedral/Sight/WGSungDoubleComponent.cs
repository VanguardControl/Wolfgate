using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>Somebody who is here only as it is sung: a visitor, as they look now, who is somewhere else. Each client draws them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSungDoubleComponent : Component
{
    /// <summary>Whom they are.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Of;
}
