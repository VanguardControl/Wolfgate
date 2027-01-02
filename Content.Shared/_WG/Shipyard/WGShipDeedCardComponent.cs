using Robust.Shared.GameStates;

namespace Content.Shared._WG.Shipyard;

/// <summary>
/// A card that is only a ship's deed: it works like an ID card with a deed wherever the deed is read, and is nobody's ID.
/// It is deleted once the deed is off it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGShipDeedCardComponent : Component;
