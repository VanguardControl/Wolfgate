using Content.Server.EUI;
using Content.Shared._WG.ShipAi;
using Content.Shared.Eui;

namespace Content.Server._WG.ShipAi;

/// <summary>The window in which an AI sells the ship it lives in.</summary>
public sealed class WGAiSellUpEui : BaseEui
{
    private readonly EntityUid _ai;
    private readonly EntityUid _helm;
    private readonly WGAiSellUpSystem _system;
    private string? _refusal;

    public WGAiSellUpEui(EntityUid ai, EntityUid helm, WGAiSellUpSystem system)
    {
        _ai = ai;
        _helm = helm;
        _system = system;
    }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        return _system.TryGetOffer(_ai, _helm, out var offer, out var refusal)
            ? new WGAiSellUpEuiState(offer.ShipName, offer.StationName, offer.Price, true, _refusal)
            : new WGAiSellUpEuiState(_system.ShipName(_ai), string.Empty, 0, false, refusal);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not WGAiSellUpMessage || IsShutDown)
            return;

        // The window belongs to the player; the ship belongs to the AI they were when they opened it.
        if (Player.AttachedEntity != _ai || _system.TrySell(_ai, _helm, out _refusal))
        {
            if (!IsShutDown)
                Close();
            return;
        }

        StateDirty();
    }
}
