using Content.Shared.Actions;
using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>Magnetic soles in a foot: magboots their owner switches on and off with an action, with the same slowdown.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGMagSolesSystem))]
public sealed partial class WGMagSolesComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled;

    [DataField]
    public float WalkModifier = 0.9f;

    [DataField]
    public float SprintModifier = 0.85f;

    [DataField]
    public EntProtoId Action = "WGActionToggleMagSoles";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "Magboots";
}

public sealed partial class WGToggleMagSolesEvent : InstantActionEvent;
