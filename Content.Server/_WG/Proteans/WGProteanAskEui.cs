using Content.Server.EUI;
using Content.Shared._WG.Proteans;
using Content.Shared.Eui;

namespace Content.Server._WG.Proteans;

/// <summary>Asks a player yes or no; closing the window is a no.</summary>
public sealed class WGProteanAskEui(string title, string body, string accept, string decline, Action<bool> answered) : BaseEui
{
    private bool _answered;

    public override EuiStateBase GetNewState()
    {
        return new WGProteanAskEuiState(title, body, accept, decline);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGProteanAskEuiMessage answer)
            return;

        Answer(answer.Accepted);
        Close();
    }

    public override void Closed()
    {
        base.Closed();
        Answer(false);
    }

    private void Answer(bool accepted)
    {
        if (_answered)
            return;

        _answered = true;
        answered(accepted);
    }
}
