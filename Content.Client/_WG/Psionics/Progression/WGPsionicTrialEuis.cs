using Content.Client._WG.Psionics.Awakening;
using Content.Client.Eui;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>Client half of the relic's trial.</summary>
public sealed class WGPsionicRelicEui : BaseEui
{
    private readonly WGPsionicRelicWindow _window;
    private bool _closed;

    public WGPsionicRelicEui()
    {
        _window = new WGPsionicRelicWindow();
        _window.OnTouch += cell => SendMessage(new WGPsionicRelicPressMessage(cell));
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
        if (state is WGPsionicRelicState relic)
            _window.Set(relic);
    }
}

/// <summary>Client half of the phantom's trial.</summary>
public sealed class WGPsionicPhantomEui : BaseEui
{
    private readonly WGPsionicPhantomWindow _window;
    private bool _closed;

    public WGPsionicPhantomEui()
    {
        _window = new WGPsionicPhantomWindow();
        _window.OnAnswer += answer => SendMessage(new WGPsionicPhantomAnswerMessage(answer));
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
        if (state is WGPsionicPhantomState phantom)
            _window.Set(phantom);
    }
}

/// <summary>Client half of a psion's awakening. It is a scene behind closed eyes, or a plain window for players who want one.</summary>
public sealed class WGPsionicChoiceEui : BaseEui
{
    private IWGPsionicPaths? _paths;
    private bool _closed;

    public override void Closed()
    {
        _closed = true;
        _paths?.Leave();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGPsionicChoiceState choice)
            return;

        _paths ??= Open();
        _paths.Set(choice);
    }

    private IWGPsionicPaths Open()
    {
        IWGPsionicPaths? paths = IoCManager.Resolve<IEntityManager>().System<WGAwakeningSystem>().Start();
        if (paths == null)
        {
            var window = new WGPsionicChoiceWindow();
            window.OpenCentered();
            paths = window;
        }

        paths.OnSay += SendMessage;
        paths.OnLeave += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
        return paths;
    }
}
