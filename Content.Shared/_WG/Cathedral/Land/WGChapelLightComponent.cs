using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>What a light says of the chapel it belongs to.</summary>
[Serializable, NetSerializable]
public enum WGChapelLight : byte
{
    /// <summary>The Choir have it. The light keeps its own colour.</summary>
    Theirs,

    /// <summary>It is turned.</summary>
    Ours,

    /// <summary>It is broken, and the light is out.</summary>
    Out,
}

/// <summary>On a chapel's altar, and on the two lamps nearest to it once it is turned. Each client gives them their colour.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGChapelLightComponent : Component
{
    [AutoNetworkedField, ViewVariables]
    public WGChapelLight Says;

    /// <summary>On a client: the colour it was last given; null for its own.</summary>
    public Color? Shown;
}
