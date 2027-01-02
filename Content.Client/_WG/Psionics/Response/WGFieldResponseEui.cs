using Content.Client.Eui;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Response;

/// <summary>Client half of the Esper panel.</summary>
public sealed class WGFieldResponseEui : BaseEui
{
    private readonly WGFieldResponseWindow _window;

    public WGFieldResponseEui()
    {
        _window = new WGFieldResponseWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSwitch += (which, on) => SendMessage(new WGFieldResponseSwitchMessage(which, on));
        _window.OnVariable += (cvar, value) => SendMessage(new WGFieldResponseVariableMessage(cvar, value));
        _window.OnKeystone += (keystone, allowed) => SendMessage(new WGFieldResponseKeystoneMessage(keystone, allowed));
        _window.OnAct += (target, act, number, text) => SendMessage(new WGFieldResponseActMessage(target, act, number, text));
        _window.OnAnnounce += (mode, sender, title, body, chip) => SendMessage(new WGFieldResponseAnnounceMessage(mode, sender, title, body, chip));
        _window.OnPresence += (strength, line) => SendMessage(new WGFieldResponsePresenceMessage(strength, line));
        _window.OnFloor += act => SendMessage(new WGFieldResponseFloorMessage(act));
        _window.OnAnomaly += order => SendMessage(new WGFieldResponseAnomalyMessage(order));
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGFieldResponseEuiState nullState)
            _window.UpdateState(nullState);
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
