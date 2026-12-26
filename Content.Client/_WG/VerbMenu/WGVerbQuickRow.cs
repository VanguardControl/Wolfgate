using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.VerbMenu;

/// <summary>Lays the quick buttons out side by side, or in two rows when there are more than fit.</summary>
public sealed class WGVerbQuickRow : Container
{
    /// <summary>The narrowest a button gets before the row is split.</summary>
    private const float MinCell = 44;

    /// <summary>A row with fewer buttons doesn't make them any wider than this many would be.</summary>
    private const int MinColumns = 4;

    private List<WGVerbQuickButton> Buttons()
    {
        return Children.OfType<WGVerbQuickButton>().Where(button => button.Visible).ToList();
    }

    private static int Columns(int count, float width)
    {
        return Math.Max(MinColumns, count * MinCell <= width ? count : (count + 1) / 2);
    }

    private static int Rows(int count, int columns)
    {
        return (count + columns - 1) / columns;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var buttons = Buttons();
        if (buttons.Count == 0 || !float.IsFinite(availableSize.X))
            return Vector2.Zero;

        var columns = Columns(buttons.Count, availableSize.X);
        var height = 0f;
        foreach (var button in buttons)
        {
            button.Measure(new Vector2(availableSize.X / columns, availableSize.Y));
            height = MathF.Max(height, button.DesiredSize.Y);
        }

        return new Vector2(0, height * Rows(buttons.Count, columns));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var buttons = Buttons();
        if (buttons.Count == 0)
            return finalSize;

        var columns = Columns(buttons.Count, finalSize.X);
        var cell = new Vector2(finalSize.X / columns, finalSize.Y / Rows(buttons.Count, columns));
        for (var i = 0; i < buttons.Count; i++)
        {
            buttons[i].Arrange(UIBox2.FromDimensions(new Vector2(i % columns * cell.X, i / columns * cell.Y), cell));
        }

        return finalSize;
    }
}
