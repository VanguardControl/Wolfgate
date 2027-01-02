using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>On a light a visitor brought: the lamps' colour until somebody notices them. Clients colour it, since most lights aren't networked.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGAgreedLightComponent : Component
{
    /// <summary>The colour of every lamp on the Shard.</summary>
    public static readonly Color Amber = Color.FromHex("#D8A86A");

    /// <summary>The light's own colour.</summary>
    [DataField, AutoNetworkedField]
    public Color Own = Color.White;

    /// <summary>It is the colour of the lamps now.</summary>
    [DataField, AutoNetworkedField]
    public bool Agrees;

    /// <summary>What colour it is now.</summary>
    public Color Shown => Agrees ? Amber : Own;
}
