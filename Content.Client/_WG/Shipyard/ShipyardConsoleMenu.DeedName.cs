using Content.Shared._NF.Shipyard.BUI;
using Robust.Client.Player;
using Robust.Shared.Utility;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>Says whose ID gets the deed when the card in the slot has another name than the buyer's.</summary>
public sealed partial class ShipyardConsoleMenu
{
    [Dependency] private IEntityManager _wgEntities = default!;
    [Dependency] private IPlayerManager _wgPlayers = default!;

    /// <summary>The name on the ID in the slot, sent with an order so the server knows the buyer was shown it.</summary>
    public string? WgForName { get; private set; }

    /// <summary>The name to warn with, set only when the ship would go onto another name's ID.</summary>
    private string? _wgOtherName;

    private void WgShowDeedName(ShipyardConsoleInterfaceState state)
    {
        WgForName = state.WGTargetIdName;
        var mine = _wgPlayers.LocalEntity is { } local && _wgEntities.TryGetComponent<MetaDataComponent>(local, out var meta)
            ? meta.EntityName
            : null;

        // A card that already holds a ship is in the slot to sell or rename it.
        _wgOtherName = state.ShipDeedTitle == null && WgForName is { } name && name.Trim() != mine?.Trim() ? name : null;
        WgDeedFor.Visible = _wgOtherName != null;
        if (_wgOtherName != null)
            WgDeedFor.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-shipyard-deed-goes-to", ("name", _wgOtherName))));
    }

    /// <summary>Makes a Purchase button's second press name who the ship is for.</summary>
    private void WgNameRecipient(VesselRow row)
    {
        if (_wgOtherName != null)
            row.Purchase.ConfirmationText = Loc.GetString("wg-shipyard-confirm-for", ("name", _wgOtherName));
    }
}
