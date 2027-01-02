using Content.Client.Eui;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._WG.Psionics.Strain;

/// <summary>Client half of the last question before an Esper gives their life away.</summary>
[UsedImplicitly]
public sealed class WGPsionicTradeEui : BaseEui
{
    private readonly WGPsionicTradeWindow _window = new();
    private bool _answered;

    public WGPsionicTradeEui()
    {
        _window.OnAnswer += Answer;
        _window.OnClose += () => Answer(false);
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGPsionicTradeEuiState trade || _answered)
            return;

        _window.SetName(trade.Name);
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _answered = true;
        _window.Close();
    }

    private void Answer(bool accepted)
    {
        if (_answered)
            return;

        _answered = true;
        SendMessage(new WGPsionicTradeAnswerMessage(accepted));
        _window.Close();
    }
}
