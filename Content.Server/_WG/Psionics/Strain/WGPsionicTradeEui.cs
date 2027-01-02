using Content.Server.EUI;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.Eui;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>The last question put to an Esper who is giving their life away. Closing the window is a no.</summary>
public sealed class WGPsionicTradeEui(string name, Action<bool> answer) : BaseEui
{
    private bool _answered;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => new WGPsionicTradeEuiState(name);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGPsionicTradeAnswerMessage answered)
            Answer(answered.Accepted);

        CloseOnce();
    }

    public override void Closed()
    {
        base.Closed();
        Answer(false);
    }

    /// <summary>Closes the window when the question no longer stands. That is no answer.</summary>
    public void Withdraw()
    {
        _answered = true;
        CloseOnce();
    }

    private void Answer(bool accepted)
    {
        if (_answered)
            return;

        _answered = true;
        answer(accepted);
    }

    private void CloseOnce()
    {
        if (!IsShutDown)
            Close();
    }
}
