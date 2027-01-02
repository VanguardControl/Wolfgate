using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

/// <summary>
///     Unassign a vessel deed from an ID card without selling the ship.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleUnassignDeedMessage : BoundUserInterfaceMessage
{
    /// <summary>The ship the window showed, so a card swapped since doesn't change which ship it is. Null at a trader's.</summary>
    public NetEntity? WGShip; // WOLFGATE(Shipyard)

    public ShipyardConsoleUnassignDeedMessage()
    {
    }
} 