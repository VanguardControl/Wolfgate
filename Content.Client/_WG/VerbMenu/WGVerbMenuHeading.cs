using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.VerbMenu;

/// <summary>A heading between the rows of the right-click menu. While hidden it still takes its room.</summary>
public sealed class WGVerbMenuHeading : Control
{
    public const string StyleClassHeading = "WGVerbMenuHeading";
    public const float HeadingHeight = 22;

    private readonly BoxContainer _content;

    public readonly string Title;

    public bool Shown
    {
        get => _content.Visible;
        set => _content.Visible = value;
    }

    public WGVerbMenuHeading(string name, string icon)
    {
        Title = name;
        SetHeight = HeadingHeight;
        HorizontalExpand = true;

        var glyph = WGFontAwesome.Label(icon, 10);
        glyph.AddStyleClass(StyleClassHeading);
        glyph.VerticalAlignment = VAlignment.Center;
        glyph.MinWidth = 16;

        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(8, 2, 8, 0),
            SeparationOverride = 6,
            Children =
            {
                glyph,
                new Label { Text = name, StyleClasses = { StyleClassHeading }, VerticalAlignment = VAlignment.Center },
            },
        };
        AddChild(_content);
    }
}

/// <summary>Room kept for a row that the server may still send.</summary>
public sealed class WGVerbMenuRoom : Control
{
}
