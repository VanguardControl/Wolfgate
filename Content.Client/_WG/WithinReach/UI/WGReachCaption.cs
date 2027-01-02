using System.Numerics;
using Content.Client._WG.Humanoid;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>
/// A name on one or two lines, from its first letter on and with an ellipsis where it doesn't fit. It asks for no width and
/// always has the height of all its lines.
/// </summary>
public sealed class WGReachCaption : Control
{
    private const string Ellipsis = "…";

    private readonly Label[] _lines;
    private string _text = string.Empty;
    private float _fitted = -1f;

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;

            _text = value;
            Refit();
        }
    }

    /// <summary>What is shown of the text, line by line.</summary>
    public string Shown => _lines.Length == 1 ? _lines[0].Text ?? string.Empty : $"{_lines[0].Text} {_lines[1].Text}".TrimEnd();

    public WGReachCaption(string styleClass, bool twoLines)
    {
        _lines = new Label[twoLines ? 2 : 1];
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center };
        for (var i = 0; i < _lines.Length; i++)
        {
            _lines[i] = new Label
            {
                Text = " ",
                ClipText = true,
                Align = twoLines ? Label.AlignMode.Center : Label.AlignMode.Left,
                StyleClasses = { styleClass },
            };
            box.AddChild(_lines[i]);
        }

        AddChild(box);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return new Vector2(0, base.MeasureOverride(availableSize).Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Fit(finalSize.X);
        return base.ArrangeOverride(finalSize);
    }

    protected override void StylePropertiesChanged()
    {
        Refit();
        base.StylePropertiesChanged();
    }

    protected override void UIScaleChanged()
    {
        Refit();
        base.UIScaleChanged();
    }

    private void Refit()
    {
        _fitted = -1f;
        InvalidateArrange();
    }

    private void Fit(float width)
    {
        if (width <= 0f || MathF.Abs(width - _fitted) < 0.25f)
            return;

        _fitted = width;
        var font = _lines[0].TryGetStyleProperty<Font>(Label.StylePropertyFont, out var styled)
            ? styled
            : UserInterfaceManager.ThemeDefaults.DefaultFont;

        // Whole pixels are lost to rounding when the line is laid out.
        var room = width - 1f;
        if (_lines.Length == 1)
        {
            SetLine(0, OneLine(_text, room, text => WidthOf(font, text)));
            return;
        }

        var (first, second) = WolfgateTileCaption.Split(_text, room, text => WidthOf(font, text));
        SetLine(0, first);
        SetLine(1, second);
    }

    /// <summary>The text, or as much of its start as fits with an ellipsis.</summary>
    public static string OneLine(string text, float width, Func<string, float> measure)
    {
        if (measure(text) <= width)
            return text;

        for (var length = text.Length - 1; length > 0; length--)
        {
            if (char.IsHighSurrogate(text[length - 1]))
                continue;

            var cut = text.Substring(0, length).TrimEnd() + Ellipsis;
            if (measure(cut) <= width)
                return cut;
        }

        return Ellipsis;
    }

    private void SetLine(int line, string text)
    {
        // A blank line still holds its height.
        var shown = text.Length == 0 ? " " : text;
        if (_lines[line].Text != shown)
            _lines[line].Text = shown;
    }

    private float WidthOf(Font font, string text)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.GetCharMetrics(rune, UIScale) is { } metrics)
                width += metrics.Advance;
        }

        return width / UIScale;
    }
}
