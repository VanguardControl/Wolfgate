using System.Linq;
using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Drydock;

/// <summary>The key under the refit lines that opens the window to fit several of them in one job.</summary>
public sealed partial class WGDrydockConsoleWindow
{
    /// <summary>The ship this window shows, which its orders are for.</summary>
    public NetEntity? Ship => _state.Ship;

    /// <summary>Raised with an order for several refit lines to ask its price.</summary>
    public event Action<string>? OnFitAllQuote;

    private readonly Button _fitAllKey = new() { HorizontalExpand = true };
    private WGDrydockFitAllWindow? _fitAll;

    private Button BuildFitAll()
    {
        _fitAllKey.Text = Loc.GetString("wg-drydock-fit-all-key");
        _fitAllKey.ToolTip = Loc.GetString("wg-drydock-fit-all-hint");
        _fitAllKey.OnPressed += _ => OpenFitAll();
        OnClose += CloseFitAll;
        return _fitAllKey;
    }

    /// <summary>Closes the window to fit several lines, which doesn't go away with this one by itself.</summary>
    public void CloseFitAll()
    {
        _fitAll?.Close();
    }

    private void OpenFitAll()
    {
        if (_fitAll != null)
        {
            _fitAll.MoveToFront();
            return;
        }

        var window = new WGDrydockFitAllWindow((materials, parts) => BillRows(materials, parts, _state.StoredMaterials));
        window.OnQuote += order => OnFitAllQuote?.Invoke(order);
        window.OnOrder += order => OnUpgradePressed?.Invoke(order, 0);
        window.OnClose += () => _fitAll = null;
        _fitAll = window;
        window.OpenCentered();
        window.UpdateState(_state, SideOrder);
    }

    /// <summary>Shows the price of the picks in the open window.</summary>
    public void ShowFitAllQuote(WGDrydockFitAllQuote quote)
    {
        _fitAll?.ShowQuote(quote);
    }

    private void UpdateFitAll(WGDrydockConsoleState state, bool blocked)
    {
        _fitAllKey.Visible = state.Upgrades.Count > 1;
        _fitAllKey.Disabled = blocked || state.Working || state.ShipName == null || !state.Upgrades.Any(line => line.Steps.Count > 0);
        if (_fitAllKey.Disabled)
            _fitAll?.Close();
        else
            _fitAll?.UpdateState(state, SideOrder);
    }
}
