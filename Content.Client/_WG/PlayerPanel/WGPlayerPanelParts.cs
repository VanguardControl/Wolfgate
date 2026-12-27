using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.PlayerPanel;

/// <summary>The style classes of the Player Panel. Their fonts, colors and boxes are in StyleWolfgate.PlayerPanel.cs.</summary>
public static class WGPanelStyle
{
    // Fonts.
    public const string Name = "WGPanelName";
    public const string Heading = "WGPanelHeading";
    public const string Mono = "WGPanelMono";

    /// <summary>Small and muted.</summary>
    public const string Small = "WGPanelSmall";

    /// <summary>Small, in a color named beside it.</summary>
    public const string Tiny = "WGPanelTiny";

    // Colors.
    public const string Text = "WGPanelText";
    public const string Muted = "WGPanelMuted";
    public const string Accent = "WGPanelAccent";
    public const string Good = "WGPanelGood";
    public const string Caution = "WGPanelCaution";
    public const string Danger = "WGPanelDanger";
    public const string Off = "WGPanelOff";

    // Boxes.
    public const string Band = "WGPanelBand";
    public const string Side = "WGPanelSide";
    public const string Well = "WGPanelWell";
    public const string Status = "WGPanelStatus";
    public const string Frame = "WGPanelFrame";
    public const string Notice = "WGPanelNotice";
    public const string Chip = "WGPanelChip";
    public const string Edge = "WGPanelEdge";
    public const string EdgeSoft = "WGPanelEdgeSoft";

    // Buttons.
    public const string Row = "WGPanelRow";
    public const string RowLit = "WGPanelRowLit";
    public const string RowPicked = "WGPanelRowPicked";
    public const string RailOn = "WGPanelRailOn";
    public const string Key = "WGPanelKey";
    public const string Tight = "WGPanelTight";
    public const string Filter = "WGPanelFilter";

    public static readonly string[] Colors = { Text, Muted, Accent, Good, Caution, Danger, Off };

    /// <summary>Gives a label another color and leaves its font.</summary>
    public static void Recolor(Control label, string color)
    {
        if (label.HasStyleClass(color))
            return;

        foreach (var other in Colors)
        {
            if (label.HasStyleClass(other))
                label.RemoveStyleClass(other);
        }

        label.AddStyleClass(color);
    }

    /// <summary>The color of a player's state, wherever it is written.</summary>
    public static string ColorOf(WGPlayerPanelState state)
    {
        return state switch
        {
            WGPlayerPanelState.Alive => Good,
            WGPlayerPanelState.Hurt => Caution,
            WGPlayerPanelState.Critical or WGPlayerPanelState.Dead => Danger,
            _ => Muted,
        };
    }
}

/// <summary>A Font Awesome glyph in the middle of a box, so glyphs of different widths line up.</summary>
public sealed class WGPanelIcon : Control
{
    private readonly int _size;
    public readonly Label Glyph = new() { HorizontalAlignment = HAlignment.Center };

    public WGPanelIcon(string? icon, string color = WGPanelStyle.Text, float width = WGPlayerPanelSizes.IconBox, int size = WGPlayerPanelSizes.Icon)
    {
        _size = size;
        SetWidth = width;
        VerticalAlignment = VAlignment.Center;
        AddChild(Glyph);
        Set(icon, color);
    }

    public void Set(string? icon, string color, WGFontAwesomeStyle? style = null)
    {
        if (icon == null)
            Glyph.Text = string.Empty;
        else
            WGFontAwesome.SetIcon(Glyph, icon, _size, style);

        WGPanelStyle.Recolor(Glyph, color);
    }
}

/// <summary>
/// What stands on a button: an icon and a text from the left. The stylesheet centers a button's own text, so it is left
/// empty.
/// </summary>
public sealed class WGPanelFace : BoxContainer
{
    private readonly string _color;
    public readonly WGPanelIcon? Icon;
    public readonly Label Text;

    public WGPanelFace(string? icon, string text, bool wide, string color = WGPanelStyle.Text)
    {
        _color = color;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = wide ? WGPlayerPanelSizes.WideIconGap : WGPlayerPanelSizes.IconGap;
        Text = new Label { Text = text, ClipText = wide, HorizontalExpand = wide };
        WGPanelStyle.Recolor(Text, WGPanelStyle.Text);
        if (icon != null)
            AddChild(Icon = new WGPanelIcon(icon, color));

        AddChild(Text);
    }

    /// <summary>Greys the face of a button that can't be pressed.</summary>
    public void Dim(bool off)
    {
        WGPanelStyle.Recolor(Text, off ? WGPanelStyle.Off : WGPanelStyle.Text);
        if (Icon != null)
            WGPanelStyle.Recolor(Icon.Glyph, off ? WGPanelStyle.Off : _color);
    }
}

/// <summary>A small square button that is only an icon.</summary>
public sealed class WGPanelKey : ContainerButton
{
    public readonly WGPanelIcon Icon;

    public WGPanelKey(string icon, string toolTip, Action pressed, string color = WGPanelStyle.Muted)
    {
        AddStyleClass(WGPanelStyle.Key);
        SetSize = new Vector2(WGPlayerPanelSizes.Key, WGPlayerPanelSizes.Key);
        VerticalAlignment = VAlignment.Center;
        ToolTip = toolTip;
        AddChild(Icon = new WGPanelIcon(icon, color, WGPlayerPanelSizes.Key - 8) { HorizontalAlignment = HAlignment.Center });
        OnPressed += _ => pressed();
    }
}

/// <summary>A word with an icon in a small box, such as a player's state.</summary>
public sealed class WGPanelChip : PanelContainer
{
    private readonly WGPanelIcon _icon = new(null, size: WGPlayerPanelSizes.SmallIcon, width: WGPlayerPanelSizes.Flag);
    private readonly Label _word = new() { StyleClasses = { WGPanelStyle.Tiny } };

    public string? Word => _word.Text;

    public WGPanelChip()
    {
        AddStyleClass(WGPanelStyle.Chip);
        SetHeight = 20;
        VerticalAlignment = VAlignment.Center;
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = WGPlayerPanelSizes.IconGap };
        row.AddChild(_icon);
        row.AddChild(_word);
        AddChild(row);
    }

    public void Set(string icon, string word, string iconColor, string wordColor)
    {
        _icon.Set(icon, iconColor);
        _word.Text = word;
        WGPanelStyle.Recolor(_word, wordColor);
    }
}

/// <summary>A part of a page: a heading with an optional count, its buttons on the same line, and the content under them.</summary>
public sealed class WGPanelBlock : BoxContainer
{
    private readonly Label _count = new() { StyleClasses = { WGPanelStyle.Small }, Visible = false };

    /// <summary>The line with the heading and the buttons.</summary>
    public readonly WGPanelHeadingRow Heading;

    public WGPanelBlock(string title, float stretchTo, params Control[] actions)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        HorizontalExpand = true;
        var left = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        left.AddChild(new Label { Text = title, StyleClasses = { WGPanelStyle.Heading } });
        left.AddChild(_count);
        var right = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
        foreach (var action in actions)
        {
            right.AddChild(action);
        }

        Heading = new WGPanelHeadingRow(left, right) { StretchTo = stretchTo, HorizontalExpand = true };
        AddChild(Heading);
    }

    /// <summary>What stands after the heading, such as how many there are; null for nothing.</summary>
    public string? Count
    {
        get => _count.Text;
        set
        {
            _count.Text = value;
            _count.Visible = value != null;
        }
    }
}

/// <summary>A text field that moves through a list with the arrow keys and empties itself on Escape.</summary>
public sealed class WGPanelSearch : LineEdit
{
    /// <summary>Raised with 1 for the next row and -1 for the one before.</summary>
    public event Action<int>? OnMove;

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (HasKeyboardFocus())
        {
            if (args.Function == EngineKeyFunctions.TextHistoryNext || args.Function == EngineKeyFunctions.TextHistoryPrev)
            {
                OnMove?.Invoke(args.Function == EngineKeyFunctions.TextHistoryNext ? 1 : -1);
                args.Handle();
                return;
            }

            if (args.Function == EngineKeyFunctions.TextReleaseFocus && Text.Length > 0)
            {
                SetText(string.Empty, true);
                args.Handle();
                return;
            }
        }

        base.KeyBindDown(args);
    }
}

/// <summary>Makes the parts the window, its columns and its sections are built from.</summary>
public static class WGPlayerPanelParts
{
    /// <summary>
    /// A button. With a warning it asks for a second press, and <paramref name="pressed"/> is told so.
    /// </summary>
    /// <param name="wide">As wide as its parent, its text cut if it has to be.</param>
    public static Button Button(string text, string? warning, Action<bool> pressed, string? icon = null, string? toolTip = null, bool wide = false)
    {
        var button = Bare(warning, pressed);
        button.AddStyleClass(StyleBase.ButtonSquare);
        button.SetHeight = WGPlayerPanelSizes.Button;
        button.VerticalAlignment = Control.VAlignment.Center;
        button.HorizontalExpand = wide;
        button.ToolTip = toolTip ?? (wide ? text : null);
        button.AddChild(new WGPanelFace(icon, text, wide, wide && warning != null && icon == WarningIcon ? WGPanelStyle.Caution : WGPanelStyle.Text));
        return button;
    }

    /// <summary>The icon of a tool that asks first.</summary>
    public const string WarningIcon = "triangle-exclamation";

    /// <summary>A button without a look of its own, which asks first if there is something to warn of.</summary>
    public static Button Bare(string? warning, Action<bool> pressed)
    {
        if (warning != null)
        {
            var warn = new WGWarnButton { Warning = warning };
            warn.OnConfirmed += _ => pressed(true);
            return warn;
        }

        var button = new Button();
        button.OnPressed += _ => pressed(false);
        return button;
    }

    /// <summary>What a button made here says.</summary>
    public static string TextOf(Control button)
    {
        return FaceOf(button)?.Text.Text ?? string.Empty;
    }

    public static WGPanelFace? FaceOf(Control button)
    {
        foreach (var child in button.Children)
        {
            if (child is WGPanelFace face)
                return face;
        }

        return null;
    }

    /// <summary>Switches a button off or on, its face with it.</summary>
    public static void SetOff(BaseButton button, bool off)
    {
        button.Disabled = off;
        FaceOf(button)?.Dim(off);
    }

    public static Label Label(string text, params string[] classes)
    {
        var label = new Label { Text = text };
        foreach (var name in classes)
        {
            label.AddStyleClass(name);
        }

        return label;
    }

    /// <summary>Text that wraps and shows brackets in a name as they are. Its color is the class's.</summary>
    public static RichTextLabel Rich(string text, string color = WGPanelStyle.Text)
    {
        var label = new RichTextLabel { HorizontalExpand = true, StyleClasses = { color } };
        SetRich(label, text);
        return label;
    }

    /// <summary>Drawn white: the class colors it, so it follows a change of skin.</summary>
    public static void SetRich(RichTextLabel label, string text)
    {
        label.SetMessage(FormattedMessage.FromUnformatted(text), Color.White);
    }

    public static BoxContainer Stack(int separation)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = separation, HorizontalExpand = true };
    }

    public static BoxContainer Side(int separation, params Control[] controls)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = separation };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    /// <summary>A line one pixel thick between two regions, upright unless it is <paramref name="flat"/>.</summary>
    public static PanelContainer Divider(string style, bool flat = false)
    {
        var line = new PanelContainer { StyleClasses = { style } };
        if (flat)
            line.SetHeight = 1;
        else
            line.SetWidth = 1;

        return line;
    }

    /// <summary>A name in the block's name column and its value, which wraps.</summary>
    public static WGPanelLine Line(string name, string value, string color = WGPanelStyle.Text)
    {
        return new WGPanelLine(Label(name, WGPanelStyle.Muted), 12, Top(Rich(value, color)));
    }

    /// <summary>A time or date, an icon if there is one, and what happened then.</summary>
    public static WGPanelLine TimeLine(string time, string text, string? icon = null, string iconColor = WGPanelStyle.Muted, string color = WGPanelStyle.Text)
    {
        var key = Label(time, WGPanelStyle.Mono);
        if (icon == null)
            return new WGPanelLine(key, 6, Top(Rich(text, color)));

        return new WGPanelLine(key, 6, new WGPanelIcon(icon, iconColor) { SetHeight = WGPlayerPanelSizes.Line, VerticalAlignment = Control.VAlignment.Top }, Top(Rich(text, color)));
    }

    private static RichTextLabel Top(RichTextLabel label)
    {
        label.VerticalAlignment = Control.VAlignment.Top;
        return label;
    }
}
