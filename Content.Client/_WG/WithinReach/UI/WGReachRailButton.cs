using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>A place in the window's column.</summary>
public sealed class WGReachRailButton : ContainerButton
{
    public const string StyleClassRail = "WGReachRail";

    public readonly WGReachPlaceId Place;

    private readonly Label _name;
    private readonly Label _count;

    public WGReachRailButton(WGReachPlaceId place)
    {
        Place = place;
        ToggleMode = true;
        MuteSounds = true;
        AddStyleClass(StyleClassRail);

        var icon = WGFontAwesome.Label(IconOf(place.Kind), 11);
        icon.MinWidth = 18;
        icon.AddStyleClass(WGReachRowControl.StyleClassSmall);
        _name = new Label { ClipText = true, HorizontalExpand = true, StyleClasses = { WGReachRowControl.StyleClassName } };
        _count = new Label { StyleClasses = { WGReachRowControl.StyleClassSmall } };
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children = { icon, _name, _count },
        });
    }

    public void Display(string name, int? count, bool selected)
    {
        _name.Text = name;
        _count.Text = count?.ToString() ?? string.Empty;
        ToolTip = name;
        Pressed = selected;
    }

    private static string IconOf(WGReachPlaceKind kind)
    {
        return kind switch
        {
            WGReachPlaceKind.Everything => "layer-group",
            WGReachPlaceKind.Spot => "location-dot",
            WGReachPlaceKind.Floor => "shoe-prints",
            WGReachPlaceKind.Surface => "table-columns",
            WGReachPlaceKind.Crate => "box-open",
            WGReachPlaceKind.Storage => "box",
            WGReachPlaceKind.Closed => "lock",
            _ => "briefcase",
        };
    }
}
