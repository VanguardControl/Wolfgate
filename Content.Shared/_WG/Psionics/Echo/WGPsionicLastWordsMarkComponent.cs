using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Echo;

/// <summary>A place where somebody died and something was heard. Clients get no more than that: the words stay on the server.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPsionicLastWordsMarkComponent : Component;
