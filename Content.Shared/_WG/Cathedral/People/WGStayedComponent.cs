using Content.Shared._WG.RoundSetup;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>On one of the Shard's people who was a visitor and has stayed. Only as it is sung can anybody tell.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGStayedComponent : Component
{
    /// <summary>What they were called. Known to the server alone, which says it to whoever looks at them with their eyes shut.</summary>
    [ViewVariables]
    public string Name = string.Empty;

    /// <summary>How they made themselves. Null for one who had no character.</summary>
    [AutoNetworkedField]
    public WGCrewPortrait? Look;
}
