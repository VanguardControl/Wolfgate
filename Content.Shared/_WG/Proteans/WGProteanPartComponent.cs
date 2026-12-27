using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// On anything made of a Protean besides its body: its seed, puddle, sludge pet, fetching blob or biting cell. It is drawn in
/// the Protean's body colour and look, with the accent in its light.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGProteanPartComponent : Component
{
    /// <summary>The Protean's body colour.</summary>
    [DataField, AutoNetworkedField]
    public Color Body = Color.FromHex("#b8c4d0");

    [DataField, AutoNetworkedField]
    public Color Accent = WGProteanComponent.DefaultAccent;

    [DataField, AutoNetworkedField]
    public WGProteanBody Look;

    /// <summary>Whether <see cref="WGProteanPartLayers.Body"/> is drawn with the look's shader, or only tinted.</summary>
    [DataField]
    public bool Treated = true;

    /// <summary>Where the seed shows through, in pixels from the sprite's top left. Null for none.</summary>
    [DataField]
    public Vector2? Light;
}

/// <summary>Sprite layers of a <see cref="WGProteanPartComponent"/>.</summary>
public enum WGProteanPartLayers : byte
{
    /// <summary>Takes the body colour.</summary>
    Body,

    /// <summary>Takes the accent.</summary>
    Light,
}
