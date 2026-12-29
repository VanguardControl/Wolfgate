using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Drydock;

/// <summary>
/// Client UI for the drydock berth console: its shared state, and this viewer's own prices as a message.
/// </summary>
public sealed class WGDrydockConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private WGDrydockConsoleWindow? _window;

    public WGDrydockConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<WGDrydockConsoleWindow>();
        _window.OnRepairPressed += OnRepairPressed;
        _window.OnBreakPressed += () => SendMessage(new WGDrydockBreakMessage());
        _window.OnCleanDriftPressed += () => SendMessage(new WGDrydockCleanDriftMessage());
        _window.OnRecordPressed += () => SendMessage(new WGDrydockRecordMessage());
        _window.OnUpgradePressed += OnUpgradePressed;
        _window.OnFitAllQuote += order => SendMessage(new WGDrydockFitAllQuoteRequestMessage(order) { Ship = _window?.Ship });
        _window.OnCancelBookingPressed += OnCancelBookingPressed;
        _window.OnBerthLightsPressed += OnBerthLightsPressed;
        _window.OnModuleRemovePressed += slot => SendMessage(new WGDrydockRemoveModuleMessage(slot));
        SendMessage(new WGDrydockQuoteRequestMessage());
    }

    private void OnBerthLightsPressed()
    {
        SendMessage(new WGDrydockToggleBerthLightsMessage());
    }

    private void OnRepairPressed()
    {
        SendMessage(new WGDrydockRepairMessage { Ship = _window?.Ship });
    }

    private void OnUpgradePressed(string upgrade, int tier)
    {
        SendMessage(new WGDrydockUpgradeMessage(upgrade, tier) { Ship = _window?.Ship });
    }

    private void OnCancelBookingPressed()
    {
        SendMessage(new WGDrydockCancelBookingMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not WGDrydockConsoleState castState)
            return;

        _window?.UpdateState(castState);
    }

    /// <summary>Takes this viewer's own prices, which the console sends apart from its shared state.</summary>
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is WGDrydockQuoteMessage quote)
            _window?.UpdateQuote(quote.Quote);
        else if (message is WGDrydockFitAllQuoteMessage all)
            _window?.ShowFitAllQuote(all.Quote);
    }

    /// <summary>The console's own window is taken down without its close event when the viewer walks away.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _window?.CloseFitAll();

        base.Dispose(disposing);
    }
}
