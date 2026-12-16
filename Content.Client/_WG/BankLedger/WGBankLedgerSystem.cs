using Content.Shared._WG.BankLedger;
using Robust.Shared.Network;

namespace Content.Client._WG.BankLedger;

/// <summary>
/// Opens the bank ledger from the PDA balance and fills it from the server (#1347), and opens staff ledger windows for
/// other players from the Player Panel.
/// </summary>
public sealed class WGBankLedgerSystem : EntitySystem
{
    private WGBankLedgerWindow? _window;
    private readonly Dictionary<NetUserId, WGBankLedgerAdminWindow> _adminWindows = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBankLedgerEvent>(OnLedger);
        SubscribeNetworkEvent<WGBankLedgerAdminEvent>(OnAdminLedger);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        foreach (var window in new List<WGBankLedgerAdminWindow>(_adminWindows.Values))
            window.Close();
    }

    /// <summary>Opens the ledger, or brings it forward, and asks for the newest rows.</summary>
    public void Open()
    {
        if (_window == null)
        {
            _window = new WGBankLedgerWindow();
            _window.OnClose += () => _window = null;
            _window.OpenCentered();
        }
        else
        {
            _window.MoveToFront();
        }

        RaiseNetworkEvent(new WGBankLedgerRequestEvent());
    }

    /// <summary>Opens a player's ledger for staff, or brings it forward, and asks the server for it.</summary>
    public void OpenAdmin(NetUserId player, string name)
    {
        if (_adminWindows.TryGetValue(player, out var window))
        {
            window.MoveToFront();
        }
        else
        {
            window = new WGBankLedgerAdminWindow(player, name);
            window.OnClose += () => _adminWindows.Remove(player);
            window.OnSlotSelected += slot => RaiseNetworkEvent(new WGBankLedgerAdminRequestEvent(player, slot));
            _adminWindows[player] = window;
            window.OpenCentered();
        }

        RaiseNetworkEvent(new WGBankLedgerAdminRequestEvent(player, null));
    }

    private void OnLedger(WGBankLedgerEvent ev)
    {
        _window?.Update(ev);
    }

    private void OnAdminLedger(WGBankLedgerAdminEvent ev)
    {
        if (_adminWindows.TryGetValue(ev.Player, out var window))
            window.Update(ev);
    }
}
