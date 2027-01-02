using Content.Server.EUI;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Eui;

namespace Content.Server._WG.Psionics.Response;

/// <summary>An offer of latency for one player: a small window with two answers.</summary>
public sealed class WGFieldResponseOfferEui(WGFieldResponseSystem system, EntityUid target) : BaseEui
{
    private bool _answered;

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGFieldResponseOfferAnswerMessage answer || _answered)
            return;

        _answered = true;
        if (Player.AttachedEntity == target)
            system.OfferAnswered(target, answer.Accepted);

        Close();
    }
}
