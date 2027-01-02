using System.Globalization;
using System.Numerics;
using System.Text;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Drydock;

/// <summary>
/// Picks the refit lines and marks to fit in one drydock job, and shows what the drydock quotes for them before the order
/// is confirmed. Every line starts picked at its highest mark.
/// </summary>
public sealed class WGDrydockFitAllWindow : FancyWindow
{
    /// <summary>Raised with an order to ask the drydock its price.</summary>
    public event Action<string>? OnQuote;

    /// <summary>Raised with the confirmed order, which carries the price or bill it was confirmed at.</summary>
    public event Action<string>? OnOrder;

    /// <summary>Widths of the mark and price columns. They are fixed, so the rows line up whatever is in them.</summary>
    private const float PipsWidth = 112, PriceWidth = 150;

    private sealed record Line(string Id, Button Toggle, WGDrydockTierPips Pips, Label Price);

    private readonly Func<Dictionary<string, int>, Dictionary<string, int>, List<WGDrydockReadoutRow>> _bill;
    private readonly BoxContainer _lineBox = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 6,
        HorizontalExpand = true,
    };
    private readonly List<Line> _lines = new();
    private readonly Dictionary<string, (bool On, int Tier)> _picks = new();
    private readonly WGDrydockReadout _total = new("wg-drydock-fit-all-total");
    private readonly WGDrydockReadout _time = new("wg-drydock-fit-all-time");
    private readonly RichTextLabel _notice = new() { HorizontalExpand = true, Margin = new Thickness(2, 0) };
    private readonly WGWarnButton _confirm = new() { HorizontalExpand = true, MinSize = new Vector2(0, 38) };

    private WGDrydockConsoleState _state = new();
    private Func<string, string> _order = id => id;
    private NetEntity? _ship;
    private WGDrydockFitAllQuote? _quote;

    /// <summary>What the last price was asked for: the order, and the console's own prices, bills and parts then.</summary>
    private string? _asked;

    /// <summary>The quote of an order just sent. The next answer tells whether it rose before the order got there.</summary>
    private WGDrydockFitAllQuote? _ordered;

    public WGDrydockFitAllWindow(Func<Dictionary<string, int>, Dictionary<string, int>, List<WGDrydockReadoutRow>> bill)
    {
        _bill = bill;
        Title = Loc.GetString("wg-drydock-fit-all");
        MinSize = new Vector2(560, 420);
        FitWindow(this, new Vector2(560, 560));

        var hint = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(2, 0) };
        hint.SetMessage(Loc.GetString("wg-drydock-fit-all-pick"), Muted);
        _total.EmptyText = Loc.GetString("drydock-console-materials-none");
        _confirm.OnConfirmed += _ => Confirm();

        var body = Column(hint, Scroll(_lineBox), _total, _time, _notice, _confirm);
        body.VerticalExpand = true;
        body.Margin = new Thickness(10);
        ContentsContainer.AddChild(body);
        Install(this);
        WindowTitle.FontColorOverride = Accent;
    }

    /// <summary>
    /// Follows the console: its lines, and what of each the ship has. <paramref name="order"/> gives the refit id a line is
    /// ordered by, with the side picked for plating.
    /// </summary>
    public void UpdateState(WGDrydockConsoleState state, Func<string, string> order)
    {
        _state = state;
        _order = order;
        if (_ship != state.Ship)
        {
            _ship = state.Ship;
            _picks.Clear();
            _asked = null;
            _ordered = null;
        }

        if (!SameLines(state.Upgrades))
        {
            _lineBox.RemoveAllChildren();
            _lines.Clear();
            foreach (var entry in state.Upgrades)
            {
                _lines.Add(BuildLine(entry));
            }

            Apply(_lineBox);
        }

        Refresh();
    }

    /// <summary>
    /// Shows the drydock's answer, unless the picks have changed since it was asked. After an order the window closes, or
    /// stays with the new price or bill if that rose in the meantime and the order was refused for it.
    /// </summary>
    public void ShowQuote(WGDrydockFitAllQuote quote)
    {
        if (quote.Order != Order(0))
            return;

        if (_ordered is { } ordered)
        {
            _ordered = null;
            if (quote.Denial != null || !Rose(quote, ordered))
            {
                Close();
                return;
            }
        }

        _quote = quote;
        Refresh();
    }

    private bool SameLines(List<WGDrydockUpgradeEntry> entries)
    {
        if (entries.Count != _lines.Count)
            return false;

        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Id != _lines[i].Id)
                return false;
        }

        return true;
    }

    private Line BuildLine(WGDrydockUpgradeEntry entry)
    {
        var id = entry.Id;
        var toggle = new Button { Text = entry.Name, ToggleMode = true, HorizontalExpand = true };
        var pips = new WGDrydockTierPips { MaxTier = entry.MaxTier, Label = entry.Lamp, VerticalAlignment = VAlignment.Center, SetWidth = PipsWidth };
        var price = new Label { SetWidth = PriceWidth, ClipText = true, Align = Robust.Client.UserInterface.Controls.Label.AlignMode.Right, VerticalAlignment = VAlignment.Center };
        toggle.OnPressed += _ =>
        {
            var pick = Pick(id);
            _picks[id] = (!pick.On, pick.Tier);
            Refresh();
        };
        pips.OnTierPressed += tier =>
        {
            _picks[id] = (true, Math.Max(tier, pips.MinSelect));
            Refresh();
        };

        _lineBox.AddChild(Row(toggle, pips, price));
        return new Line(id, toggle, pips, price);
    }

    /// <summary>Whether a line is picked and at which tier; at its highest until the player says otherwise.</summary>
    private (bool On, int Tier) Pick(string id)
    {
        if (_picks.TryGetValue(id, out var pick))
            return pick;

        return (true, _state.Upgrades.Find(entry => entry.Id == id)?.MaxTier ?? 0);
    }

    /// <summary>Whether a quote asks more than an earlier one, in thalers or in any material or part.</summary>
    private static bool Rose(WGDrydockFitAllQuote quote, WGDrydockFitAllQuote before)
    {
        return quote.Price > before.Price || WGRefitBundle.Exceeds(Bill(quote), Bill(before));
    }

    private static Dictionary<string, int> Bill(WGDrydockFitAllQuote quote)
    {
        return WGRefitBundle.Bill(quote.Materials, quote.Parts);
    }

    /// <summary>The order for the lines picked now, confirmed at a price or a bill.</summary>
    private string Order(int price, Dictionary<string, int>? bill = null)
    {
        var picks = new List<(string, int)>();
        foreach (var line in _lines)
        {
            var (on, tier) = Pick(line.Id);
            if (on)
                picks.Add((_order(line.Id), tier));
        }

        return WGRefitBundle.Key(picks, price, bill);
    }

    /// <summary>
    /// Asks for a new price when the picks, the console's prices or its bills changed, and brings every control up to date.
    /// </summary>
    private void Refresh()
    {
        var any = false;
        var key = new StringBuilder(Order(0));
        foreach (var entry in _state.Upgrades)
        {
            any |= Pick(entry.Id).On;
            key.Append("|").Append(entry.Tier).Append("/").Append(entry.NextTier);
            foreach (var step in entry.Steps)
            {
                key.Append("/").Append(step.Price);
                foreach (var (id, amount) in step.Materials)
                {
                    key.Append("+").Append(id).Append("=").Append(amount);
                }
            }
        }

        // Stored parts take the place of materials, which changes the bill and no price.
        if (_state.PaysWithMaterials && !_state.Booking)
        {
            foreach (var part in _state.StoredParts)
            {
                key.Append("|").Append(part.Prototype).Append("=").Append(part.Count);
            }
        }

        var asked = key.ToString();
        if (asked != _asked)
        {
            _asked = asked;
            _quote = null;
            _ordered = null;
            if (any)
                OnQuote?.Invoke(Order(0));
        }

        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var entry = _state.Upgrades[i];
            var (on, tier) = Pick(line.Id);
            line.Toggle.Pressed = on;
            line.Pips.Tier = entry.Tier;
            line.Pips.Lit = on;
            line.Pips.Selected = on ? tier : 0;
            line.Pips.MinSelect = entry.MaxTier > 1 ? Math.Max(1, entry.NextTier) : 0;

            var has = _quote != null && _quote.Lines.ContainsKey(line.Id);
            line.Price.FontColorOverride = has ? Accent : Muted;
            line.Price.Text = !on || _quote == null ? string.Empty
                : !has ? Loc.GetString("wg-drydock-fit-all-none")
                : _state.PaysWithMaterials && !_state.Booking ? string.Empty
                : Credits(_quote.Lines[line.Id]);
        }

        ShowTotal(any);
    }

    private void ShowTotal(bool any)
    {
        var materials = _state.PaysWithMaterials && !_state.Booking;
        var ready = _quote is { Denial: null };
        _total.Lit = _time.Lit = ready;
        _total.SetRows(null);
        if (!ready)
        {
            _total.Value = _time.Value = Loc.GetString("wg-drydock-fit-all-waiting");
        }
        else
        {
            _time.Value = Loc.GetString("drydock-ui-clock", ("minutes", _quote!.Seconds / 60), ("seconds", (_quote.Seconds % 60).ToString("D2")));
            if (materials)
                _total.SetRows(_bill(_quote.Materials, _quote.Parts));
            else
                _total.Value = Credits(_quote.Price);
        }

        var denial = any ? _quote?.Denial : Loc.GetString("wg-drydock-fit-all-unpicked");
        _notice.Visible = denial != null;
        _notice.SetMessage(denial ?? string.Empty, Skin.Caution);

        _confirm.Text = Loc.GetString(_state.Booking ? "wg-drydock-fit-all-book" : "wg-drydock-fit-all-confirm");
        _confirm.Warning = materials
            ? Loc.GetString("wg-drydock-fit-all-warning-materials")
            : Loc.GetString(_state.Booking ? "wg-drydock-fit-all-warning-book" : "wg-drydock-fit-all-warning",
                ("price", (_quote?.Price ?? 0).ToString("N0", CultureInfo.InvariantCulture)));
        _confirm.Disabled = !any || !ready
            || materials && !WGDrydockConsoleWindow.Covers(_quote!.Materials, _state.StoredMaterials);
    }

    private void Confirm()
    {
        if (_quote is not { Denial: null } quote)
            return;

        var order = Order(0);
        _ordered = quote;
        _quote = null;
        OnOrder?.Invoke(Order(quote.Price, Bill(quote)));
        OnQuote?.Invoke(order);
        Refresh();
    }

    private static string Credits(int price)
    {
        return Loc.GetString("drydock-ui-credits", ("price", price.ToString("N0", CultureInfo.InvariantCulture)));
    }
}
