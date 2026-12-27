using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On someone going through a cuffed Protean's harness. What another person wears is out of reach by the usual rules,
/// so this lets their window on it stay open while they are beside the Protean.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGProteanSearcherComponent : Component
{
    /// <summary>The harness they have open.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Harness;
}

/// <summary>Completes searching a cuffed Protean's harness; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanSearchDoAfterEvent : SimpleDoAfterEvent;
