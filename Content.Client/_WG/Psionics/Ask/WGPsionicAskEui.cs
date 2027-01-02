using Content.Client.Eui;
using Content.Shared._WG.Psionics;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._WG.Psionics.Ask;

/// <summary>Client half of a question an Esper puts to somebody before doing a thing to them.</summary>
[UsedImplicitly]
public sealed class WGPsionicAskEui : BaseEui
{
    private readonly WGPsionicAskWindow _window = new();
    private bool _answered;

    public WGPsionicAskEui()
    {
        _window.OnAnswer += Answer;
        _window.OnClose += () => Answer(false);
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGPsionicAskEuiState ask || _answered)
            return;

        _window.Set(ask.Topic, ask.Name);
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
        SendMessage(new WGPsionicAskAnswerMessage(accepted));
        _window.Close();
    }
}
