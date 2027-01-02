using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

/// <summary>
///     Rename a ship registered to the deed on the ID card
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleRenameMessage : BoundUserInterfaceMessage
{
    public string NewName;

    /// <summary>The ship the window showed, so a card swapped since doesn't change which ship it is. Null at a trader's.</summary>
    public NetEntity? WGShip; // WOLFGATE(Shipyard)

    public ShipyardConsoleRenameMessage(string newName)
    {
        NewName = newName;
    }
}
