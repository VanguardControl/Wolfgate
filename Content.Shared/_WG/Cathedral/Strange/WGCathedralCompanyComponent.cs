using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Strange;

/// <summary>On a visitor to the Shard with whom somebody walks: whoever's place it is that was kept for them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCathedralCompanyComponent : Component
{
    /// <summary>It is their own place, and so the one who walks beside them is in shoes, like them.</summary>
    [DataField, AutoNetworkedField]
    public bool Own;
}
