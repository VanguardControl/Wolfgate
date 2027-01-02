using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>One of the Shard's own, who walks with shut eyes. What others see of it: whether the eyes are open, and whether it kneels.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPilgrimComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool EyesOpen;

    [DataField, AutoNetworkedField]
    public bool Kneeling;

    /// <summary>They have noticed somebody and stopped humming. The road is quieter for it.</summary>
    [DataField, AutoNetworkedField]
    public bool Quiet;

    /// <summary>They walk with a stave, and it is heard on the road every fourth step.</summary>
    [DataField, AutoNetworkedField]
    public bool Stave;

    /// <summary>They carry a candle in a bowl, except on an evening when everybody has something else with them.</summary>
    [DataField, AutoNetworkedField]
    public bool Candle;
}
