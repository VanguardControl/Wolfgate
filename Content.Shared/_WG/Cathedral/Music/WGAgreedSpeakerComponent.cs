using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Music;

/// <summary>On a speaker that was carried onto the Shard and has heard its bell: it plays what everyone is singing, in time with everyone.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGAgreedSpeakerComponent : Component
{
    /// <summary>Tiles from which it is heard.</summary>
    public const float Range = 9f;
}
