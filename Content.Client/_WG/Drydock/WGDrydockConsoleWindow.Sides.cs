using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface.Controls;
using static Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Drydock;

/// <summary>The side picker under each hull plating line: the whole ship, or its front, back, left or right.</summary>
public sealed partial class WGDrydockConsoleWindow
{
    private static readonly WGRefitSide?[] SideChoices =
    {
        null, WGRefitSide.Front, WGRefitSide.Back, WGRefitSide.Left, WGRefitSide.Right,
    };

    /// <summary>The side picked for each plating line; a line with none is bought for the whole ship.</summary>
    private readonly Dictionary<string, WGRefitSide> _sides = new();

    private readonly Dictionary<string, (BoxContainer Row, List<(WGRefitSide? Side, Button Button)> Buttons)> _sidePickers = new();

    /// <summary>Builds a line's side keys, hidden until the server says the line is sold by the side.</summary>
    private BoxContainer BuildSidePicker(string id)
    {
        var row = Row();
        row.SeparationOverride = 2;
        row.Visible = false;
        var buttons = new List<(WGRefitSide?, Button)>();
        foreach (var choice in SideChoices)
        {
            var button = new Button { Text = SideName(choice), ToggleMode = true, HorizontalExpand = true };
            button.AddStyleClass("WgCompact");
            button.OnPressed += _ =>
            {
                if (choice is { } side)
                    _sides[id] = side;
                else
                    _sides.Remove(id);
                UpdateRefits(_state, _blocked);
            };
            row.AddChild(button);
            buttons.Add((choice, button));
        }

        _sidePickers[id] = (row, buttons);
        return row;
    }

    /// <summary>The order a line's key sends: the whole line, or the picked side of it.</summary>
    private string SideOrder(string id)
    {
        return _sides.TryGetValue(id, out var side) ? WGRefitSideOrder.Key(id, side) : id;
    }

    /// <summary>A line as its picked side reads, with that side's price and bill, and its keys brought up to date.</summary>
    private WGDrydockUpgradeEntry Sided(WGDrydockUpgradeEntry entry, bool working)
    {
        if (!_sidePickers.TryGetValue(entry.Id, out var picker))
            return entry;

        picker.Row.Visible = entry.Sides.Count > 0 && !working;
        WGDrydockSideEntry? picked = null;
        foreach (var (choice, button) in picker.Buttons)
        {
            var chosen = _sides.TryGetValue(entry.Id, out var side) ? choice == side : choice == null;
            button.Pressed = chosen;
            var offer = choice is { } own ? entry.Sides.Find(s => s.Side == own) : null;
            button.ToolTip = Loc.GetString("wg-drydock-side-walls", ("count", choice == null ? TotalWalls(entry) : offer?.Walls ?? 0));
            if (chosen)
                picked = offer;
        }

        if (picked == null)
            return entry;

        return new WGDrydockUpgradeEntry
        {
            Id = WGRefitSideOrder.Key(entry.Id, picked.Side),
            Name = entry.Name,
            Mark = entry.Mark,
            Lamp = entry.Lamp,
            Units = entry.Units,
            Tier = entry.Tier,
            MaxTier = entry.MaxTier,
            NextTier = picked.Walls > 0 ? entry.NextTier : 0,
            NextPrice = picked.Price,
            NextMaterials = picked.Materials,
        };
    }

    private static int TotalWalls(WGDrydockUpgradeEntry entry)
    {
        var total = 0;
        foreach (var side in entry.Sides)
            total += side.Walls;
        return total;
    }

    private static string SideName(WGRefitSide? side)
    {
        return Loc.GetString(side switch
        {
            WGRefitSide.Front => "wg-drydock-side-front",
            WGRefitSide.Back => "wg-drydock-side-back",
            WGRefitSide.Left => "wg-drydock-side-left",
            WGRefitSide.Right => "wg-drydock-side-right",
            _ => "wg-drydock-side-all",
        });
    }
}
