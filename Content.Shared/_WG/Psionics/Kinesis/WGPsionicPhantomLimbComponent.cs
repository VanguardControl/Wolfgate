using Content.Shared.Body.Part;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Kinesis;

/// <summary>Phantom Hand: a limb this body lost, doing its work all the same while a psion holds it there.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPsionicPhantomLimbComponent : Component
{
    /// <summary>What is missing: an arm with its hand, a hand alone, or a leg with its foot.</summary>
    [DataField, AutoNetworkedField]
    public BodyPartType Limb = BodyPartType.Arm;

    [DataField, AutoNetworkedField]
    public bool Right;

    [DataField, AutoNetworkedField]
    public Color Colour = Color.White;

    /// <summary>Who is holding it there.</summary>
    [ViewVariables]
    public EntityUid Psion;

    /// <summary>The hand it adds to the body, if it is an arm's.</summary>
    [ViewVariables]
    public string? Hand;

    /// <summary>What carries the body in the leg's place, if it is a leg's.</summary>
    [ViewVariables]
    public EntityUid? Leg;
}
