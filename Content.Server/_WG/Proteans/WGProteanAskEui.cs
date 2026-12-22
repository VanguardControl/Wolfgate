using Content.Server.EUI;
using Content.Shared._WG.Proteans;
using Content.Shared.Eui;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Asks a player yes or no; closing the window is a no. The answer comes with the state of the tick box, if there is one.
/// </summary>
public sealed class WGProteanAskEui(WGProteanAskEuiState question, Action<bool, bool> answered) : BaseEui
{
    private bool _answered;

    public override EuiStateBase GetNewState()
    {
        return question;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGProteanAskEuiMessage answer)
            return;

        Answer(answer.Accepted, answer.Option && question.Option != null);
        Close();
    }

    public override void Closed()
    {
        base.Closed();
        Answer(false, false);
    }

    /// <summary>Takes the question back unanswered.</summary>
    public void Lapse()
    {
        _answered = true;
        Close();
    }

    private void Answer(bool accepted, bool option)
    {
        if (_answered)
            return;

        _answered = true;
        answered(accepted, option);
    }
}
