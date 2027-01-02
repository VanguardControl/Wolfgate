using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

/// <summary>
///     Sell a Vessel from the console. The button holds no info and is doing a validation check for a deed client side, but we will still check on the server.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleSellMessage : BoundUserInterfaceMessage
{
    /// <summary>The ship the window showed, so a card swapped since doesn't change which ship it is. Null at a trader's.</summary>
    public NetEntity? WGShip; // WOLFGATE(Shipyard)

    public ShipyardConsoleSellMessage()
    {
    }
}
