using Content.Shared._WG.Cathedral;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Cathedral;

/// <summary>Opens the Wall of Names window from a panel in the Cloister of Names.</summary>
public sealed class WGWallOfNamesBoundUserInterface : BoundUserInterface
{
    private WGWallOfNamesWindow? _window;

    public WGWallOfNamesBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGWallOfNamesWindow>();
        _window.OnPage += (page, query) => SendMessage(new WGWallOfNamesPageMessage(page, query));
        SendMessage(new WGWallOfNamesPageMessage(0, string.Empty));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGWallOfNamesState wall)
            _window?.Show(wall);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WGWallOfNamesPage page)
            _window?.Show(page);
    }
}
