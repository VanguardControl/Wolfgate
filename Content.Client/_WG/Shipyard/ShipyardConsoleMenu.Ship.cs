namespace Content.Client._NF.Shipyard.UI;

/// <summary>Ties the menu's sell, unassign and rename buttons to the ship they were pressed for.</summary>
public sealed partial class ShipyardConsoleMenu
{
    /// <summary>The ship on the card in the console's slot, as last shown.</summary>
    public NetEntity? WgShip { get; private set; }

    /// <summary>Notes the ship shown now. A button waiting for its second click was pressed for the one before, so it asks again.</summary>
    private void WgShowShip(NetEntity? ship)
    {
        if (ship == WgShip)
            return;

        WgShip = ship;
        SellShipButton.WgCancel();
        UnassignDeedButton.WgCancel();
    }
}
