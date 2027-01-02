using Content.Client.Eui;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Undercurrent;

/// <summary>Client half of the psion's picker.</summary>
public sealed class WGUndercurrentPickEui : BaseEui
{
    private readonly WGUndercurrentPickWindow _window;
    private bool _closed;

    public WGUndercurrentPickEui()
    {
        _window = new WGUndercurrentPickWindow();
        _window.OnPick += SendMessage;
        _window.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _closed = true;
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGUndercurrentPickState pick)
            _window.Set(pick);
    }
}

/// <summary>Client half of the card.</summary>
public sealed class WGUndercurrentAskEui : BaseEui
{
    private readonly WGUndercurrentAskWindow _window;
    private bool _closed;

    public WGUndercurrentAskEui()
    {
        _window = new WGUndercurrentAskWindow();
        _window.OnAnswer += answer =>
        {
            _closed = true;
            SendMessage(new WGUndercurrentAskMessage(answer));
            _window.Close();
        };
        _window.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _closed = true;
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGUndercurrentAskState ask)
            _window.Set(ask.Psion);
    }
}
