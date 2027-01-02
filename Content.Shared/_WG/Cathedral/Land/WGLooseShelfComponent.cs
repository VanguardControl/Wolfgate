using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>A shelf in the crypts that is a door. It rolls aside, over the wall beside it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGLooseShelfComponent : Component
{
    /// <summary>How far it is rolled aside, 0 to 1, as this client draws it.</summary>
    [ViewVariables]
    public float Aside;
}
