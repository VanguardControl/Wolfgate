using Content.Server.EUI;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Eui;

namespace Content.Server._WG.Cyborgs;

/// <summary>Asks an AI's player whether they mean to leave the core. Closing the window is a no.</summary>
public sealed class WGAiLeaveEui(EntityUid ai, WGAiCoreExitSystem system) : BaseEui
{
    private string _shown = string.Empty;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        _shown = system.WhatHappens(ai);
        return new WGAiLeaveEuiState(_shown);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGAiLeaveMessage || IsShutDown)
            return;

        // What they said yes to isn't what would happen any more, as when their own body went out of reach.
        if (system.WhatHappens(ai) != _shown)
        {
            StateDirty();
            return;
        }

        system.LeaveNow(ai, Player);
        if (!IsShutDown)
            Close();
    }
}
