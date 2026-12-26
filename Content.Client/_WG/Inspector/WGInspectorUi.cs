using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Inspector;

/// <summary>The small controls the Inspector's windows are made of.</summary>
public static class WGInspectorUi
{
    private const int IconSize = 10;

    /// <summary>The player's skin, for colours that carry a state.</summary>
    public static WolfgateSkin Skin => WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));

    public static BoxContainer Row(params Control[] children)
    {
        return Box(BoxContainer.LayoutOrientation.Horizontal, children);
    }

    public static BoxContainer Column(params Control[] children)
    {
        return Box(BoxContainer.LayoutOrientation.Vertical, children);
    }

    private static BoxContainer Box(BoxContainer.LayoutOrientation orientation, Control[] children)
    {
        var box = new BoxContainer { Orientation = orientation, SeparationOverride = 4, HorizontalExpand = true };
        foreach (var child in children)
        {
            box.AddChild(child);
        }

        return box;
    }

    /// <summary>A small button with an icon in place of a label, and a tooltip that says what it does.</summary>
    public static Button Icon(string icon, string tooltip, Action? pressed = null)
    {
        var button = new Button();
        MakeIcon(button, icon, tooltip);
        if (pressed != null)
            button.OnPressed += _ => pressed();

        return button;
    }

    /// <summary>Like <see cref="Icon"/>, for what can't be undone.</summary>
    public static WGWarnButton WarnIcon(string icon, string tooltip, string warning, Action confirmed)
    {
        var button = new WGWarnButton { Warning = warning };
        MakeIcon(button, icon, tooltip);
        button.OnConfirmed += _ => confirmed();
        return button;
    }

    private static void MakeIcon(Button button, string icon, string tooltip)
    {
        WGFontAwesome.SetIcon(button.Label, icon, IconSize);
        button.MinSize = new Vector2(26, 26);
        button.VerticalAlignment = Control.VAlignment.Center;
        button.ToolTip = tooltip;
    }

    /// <summary>A button with a label.</summary>
    public static Button Text(string label, Action pressed)
    {
        var button = new Button { Text = label, VerticalAlignment = Control.VAlignment.Center };
        button.OnPressed += _ => pressed();
        return button;
    }

    /// <summary>A line of text that is cut to its room.</summary>
    public static Label Line(string text, string? style = null)
    {
        var label = new Label { Text = text, ClipText = true, HorizontalExpand = true, VerticalAlignment = Control.VAlignment.Center };
        if (style != null)
            label.StyleClasses.Add(style);

        return label;
    }

    /// <summary>A section's heading.</summary>
    public static Label Heading(string text)
    {
        return new Label { Text = text, StyleClasses = { "LabelHeading" }, Margin = new Thickness(0, 6, 0, 0), ClipText = true };
    }
}

/// <summary>Text that wraps to its room and is never read as markup.</summary>
public sealed class WGInspectorNote : RichTextLabel
{
    private string _text = string.Empty;

    public WGInspectorNote()
    {
        HorizontalExpand = true;
        Visible = false;
    }

    /// <summary>What it says now.</summary>
    public string Shown => _text;

    /// <summary>Shows a text in a colour; nothing takes no room.</summary>
    public void Say(string text, Color color)
    {
        _text = text;
        Visible = text.Length > 0;
        SetMessage(text, color);
    }
}
