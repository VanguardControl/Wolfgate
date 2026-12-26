using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>A small button with an icon, in the window's own style.</summary>
public sealed class WGReachIconButton : ContainerButton
{
    /// <summary>The window's small buttons, with an icon or a word.</summary>
    public const string StyleClassKey = "WGReachKey";

    private readonly Label _icon;

    public WGReachIconButton(string icon, string tooltip)
    {
        AddStyleClass(StyleClassKey);
        ToolTip = tooltip;
        MinWidth = 26;
        VerticalAlignment = VAlignment.Center;
        _icon = WGFontAwesome.Label(icon, 11);
        _icon.HorizontalAlignment = HAlignment.Center;
        AddChild(_icon);
    }

    public void SetIcon(string icon)
    {
        WGFontAwesome.SetIcon(_icon, icon, 11);
    }
}
