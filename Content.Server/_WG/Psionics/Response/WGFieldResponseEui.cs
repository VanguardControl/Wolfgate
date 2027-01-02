using Content.Server.EUI;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Eui;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Server half of the Esper panel.</summary>
public sealed class WGFieldResponseEui(WGFieldResponseSystem system) : BaseEui
{
    private string? _status;
    private bool _error;

    public override void Opened()
    {
        system.Panels.Add(this);
        StateDirty();
    }

    public override void Closed()
    {
        system.Panels.Remove(this);
    }

    public override EuiStateBase GetNewState()
    {
        return system.PanelState(_status, _error, Player);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown)
            return;

        if (!system.MayDirect(Player))
        {
            Close();
            return;
        }

        if (msg is not WGFieldResponseRefreshMessage)
        {
            var (status, error) = system.HandlePanel(Player, msg);
            if (status != null)
                (_status, _error) = (status, error);
        }

        StateDirty();
    }
}
