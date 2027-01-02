using Content.Client.Eui;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Response;

/// <summary>Client half of the offer of latency.</summary>
public sealed class WGFieldResponseOfferEui : BaseEui
{
    private readonly WGFieldResponseOfferWindow _window;
    private bool _answered;

    public WGFieldResponseOfferEui()
    {
        _window = new WGFieldResponseOfferWindow();
        _window.OnAnswer += accepted =>
        {
            _answered = true;
            SendMessage(new WGFieldResponseOfferAnswerMessage(accepted));
            _window.Close();
        };
        _window.OnClose += () =>
        {
            if (!_answered)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }
}
