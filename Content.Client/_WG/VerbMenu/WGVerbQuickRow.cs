using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// Lays the quick buttons out side by side, or in two rows if a name wouldn't fit. That is settled when the menu opens: a
/// name that comes later must not move the list below.
/// </summary>
public sealed class WGVerbQuickRow : Container
{
    private int? _columns;

    /// <summary>Settles the rows anew the next time, for other actions on the buttons.</summary>
    public void Forget()
    {
        _columns = null;
        InvalidateMeasure();
    }

    private List<WGVerbQuickButton> Buttons()
    {
        return Children.OfType<WGVerbQuickButton>().Where(button => button.Visible).ToList();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var buttons = Buttons();
        if (buttons.Count == 0 || !float.IsFinite(availableSize.X))
            return Vector2.Zero;

        // The font comes with the style, which a button that was never measured doesn't have yet.
        foreach (var button in buttons)
        {
            if (!button.HasFont())
                button.Measure(availableSize);
        }

        // Without a font nothing can be said about widths.
        if (_columns == null && buttons.All(button => button.HasFont()))
            _columns = buttons.Count > 2 && buttons.Any(button => !button.Fits(availableSize.X / buttons.Count)) ? 2 : buttons.Count;

        var columns = Math.Clamp(_columns ?? buttons.Count, 1, buttons.Count);
        var width = availableSize.X / columns;
        var height = 0f;
        foreach (var button in buttons)
        {
            button.Fit(width);
            button.Measure(new Vector2(width, availableSize.Y));
            height = MathF.Max(height, button.DesiredSize.Y);
        }

        return new Vector2(0, height * ((buttons.Count + columns - 1) / columns));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var buttons = Buttons();
        if (buttons.Count == 0)
            return finalSize;

        var columns = Math.Clamp(_columns ?? buttons.Count, 1, buttons.Count);
        var cell = new Vector2(finalSize.X / columns, finalSize.Y / ((buttons.Count + columns - 1) / columns));
        for (var i = 0; i < buttons.Count; i++)
        {
            buttons[i].Arrange(UIBox2.FromDimensions(new Vector2(i % columns * cell.X, i / columns * cell.Y), cell));
        }

        return finalSize;
    }
}
