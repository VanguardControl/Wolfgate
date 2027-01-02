using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._WG.Asf;

/// <summary>Shows whoever holds this item an arrow to a place, beside the item's name.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGBearingComponent : Component
{
    /// <summary>Where it points, or null while it points nowhere.</summary>
    [ViewVariables, AutoNetworkedField]
    public MapCoordinates? Target;

    /// <summary>What it points to.</summary>
    [ViewVariables, AutoNetworkedField]
    public LocId? Label;

    /// <summary>The line shown while it points nowhere, or null for none.</summary>
    [DataField]
    public LocId? Idle;

    /// <summary>Whether the distance is shown too.</summary>
    [DataField]
    public bool ShowDistance = true;

    /// <summary>Whether its own coordinates are shown above the arrow, as a GPS shows them.</summary>
    [DataField]
    public bool ShowPosition;
}
