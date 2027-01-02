using System.Linq;
using Content.Server._WG.PlayerPanel.Inventory;
using Robust.Server.GameStates;

namespace Content.Server._WG.PlayerPanel;

public sealed partial class WGPlayerPanelEui
{
    /// <summary>What was sent for the picture in the header, wherever it is.</summary>
    private readonly HashSet<EntityUid> _pictured = new();

    /// <summary>
    /// Sends the viewer the player's body wherever it is, so the header can draw it as it looks, for as long as the panel
    /// shows it. That is the body with its parts and what it wears and holds, and none of what is in the bags.
    /// </summary>
    private void SetPicture(EntityUid? body)
    {
        var wanted = new HashSet<EntityUid>();
        if (body is { } shown && _entMan.EntityExists(shown))
            _entMan.System<WGCarriedSystem>().AddPictured(shown, wanted);

        if (_pictured.SetEquals(wanted))
            return;

        var overrides = _entMan.System<PvsOverrideSystem>();
        foreach (var gone in _pictured.Where(uid => !wanted.Contains(uid)).ToList())
        {
            _pictured.Remove(gone);
            if (_entMan.EntityExists(gone))
                overrides.RemoveForceSend(gone, Player);
        }

        foreach (var uid in wanted)
        {
            if (_pictured.Add(uid))
                overrides.AddForceSend(uid, Player);
        }
    }
}
