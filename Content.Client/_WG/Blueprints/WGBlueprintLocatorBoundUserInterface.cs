using Content.Shared._WG.Blueprints;
using Content.Shared.Research.Components;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Blueprints;

/// <summary>Opens the R&D console window and sends its requests.</summary>
public sealed class WGBlueprintLocatorBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private WGBlueprintLocatorWindow? _window;

    public WGBlueprintLocatorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<WGBlueprintLocatorWindow>();
        _window.OnLocate += (patterns, inSpace) => SendMessage(new WGBlueprintLocateMessage(patterns, inSpace));
        _window.OnBuy += (technology, price) => SendMessage(new WGBlueprintBuyMessage(technology, price));
        _window.OnAbandon += () => SendMessage(new WGBlueprintAbandonMessage());
        _window.OnServer += () => SendMessage(new ConsoleServerSelectionMessage());
        SendMessage(new WGBlueprintViewRequestMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is WGBlueprintLocatorState cast)
            _window?.UpdateState(cast);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is WGBlueprintRefusedMessage refused)
            _window?.ShowRefusal(refused.Reason);
        else if (message is WGBlueprintViewMessage view)
            _window?.UpdateView(view);
    }
}
