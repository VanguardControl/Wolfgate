using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// An AI that can leave its core from the Ship Systems window. One that came by a ghost role has an action for it too; one
/// that started as its ship's AI hasn't, as there is nothing for it to come back to.
/// </summary>
[RegisterComponent]
public sealed partial class WGAiLeaveCoreComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionLeaveAiCore";

    [ViewVariables]
    public EntityUid? ActionEntity;
}
