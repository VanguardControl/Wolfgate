using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Keystones;

/// <summary>A psion holding the Lance: where the beam ends, and its colour. Sent to everyone who can see them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicLanceBeamComponent : Component
{
    /// <summary>Where the trace stopped, in map coordinates on the psion's map.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 End;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;
}
