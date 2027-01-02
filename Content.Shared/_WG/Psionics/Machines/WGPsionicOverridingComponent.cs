using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Machines;

/// <summary>A psion at work on a console across the room, for as long as its window is open.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicOverridingComponent : Component
{
    /// <summary>The console.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Target;

    /// <summary>How far from it they can go, in tiles.</summary>
    [DataField]
    public float Range = 12f;
}
