using Content.Server.EUI;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared.Eui;

namespace Content.Server._WG.Psionics.Undercurrent;

/// <summary>The psion's picker for one Undercurrent power. Everything it sends is checked by the system.</summary>
public sealed class WGUndercurrentPickEui(WGUndercurrentSystem system, EntityUid psion, WGUndercurrentKind kind, string target, Color colour)
    : BaseEui
{
    public override void Opened()
    {
        StateDirty();
    }

    public override void Closed()
    {
        system.PickerClosed(psion, this);
    }

    public override EuiStateBase GetNewState()
    {
        return new WGUndercurrentPickState(kind, target, colour);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGUndercurrentPickMessage pick && Player.AttachedEntity == psion)
            system.Use(psion, kind, pick);
    }
}

/// <summary>The card someone gets the first time a psion reaches for them: let them, not now, or never this round.</summary>
public sealed class WGUndercurrentAskEui(WGUndercurrentSystem system, EntityUid psion, EntityUid target, string name) : BaseEui
{
    private bool _answered;

    public override void Opened()
    {
        StateDirty();
    }

    public override void Closed()
    {
        if (!_answered)
            system.Answered(psion, target, WGUndercurrentAnswer.NotNow);
    }

    public override EuiStateBase GetNewState()
    {
        return new WGUndercurrentAskState(name);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGUndercurrentAskMessage answer || _answered)
            return;

        _answered = true;
        if (Player.AttachedEntity == target)
            system.Answered(psion, target, answer.Answer);

        Close();
    }
}
