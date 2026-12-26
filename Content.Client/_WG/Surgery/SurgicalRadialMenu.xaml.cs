using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.XAML;
using Robust.Shared.Maths;

namespace Content.Client._WG.Surgery;

/// <summary>Radial wheel of the surgical operations currently available on a patient.</summary>
public sealed partial class SurgicalRadialMenu : RadialMenu
{
    public SurgicalRadialMenu()
    {
        RobustXamlLoader.Load(this);

        SetSize = new Vector2(450, 450);
        MinSize = new Vector2(450, 450);
        Resizable = false;

        var theme = new WGSurgeryTheme();
        var closePanel = new PanelContainer
        {
            SetSize = new Vector2(56, 56),
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            PanelOverride = theme.TextureBox("pill_bordered.png", 4, new Thickness(0), theme.GlassRaised),
            MouseFilter = MouseFilterMode.Ignore,
        };
        var closeIcon = WGFontAwesome.TextureRect("xmark", 22);
        closeIcon.Modulate = theme.Accent;
        closePanel.AddChild(closeIcon);
        ContextualButton.AddChild(closePanel);
        ContextualButton.ToolTip = Loc.GetString("surgery-radial-close");
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        var center = finalSize * 0.5f;
        ContextualButton.SetSize = new Vector2(64, 64);
        LayoutContainer.SetPosition(ContextualButton, center - new Vector2(32, 32));
        return result;
    }
}
