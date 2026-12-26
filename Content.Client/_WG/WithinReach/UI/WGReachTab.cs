using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>The tab above the hands that says how much is in reach while the window is shut.</summary>
public sealed class WGReachTab : ContainerButton
{
    private readonly Label _text;

    public WGReachTab()
    {
        AddStyleClass(WGReachIconButton.StyleClassKey);
        HorizontalAlignment = HAlignment.Center;
        ToolTip = Loc.GetString("wg-within-reach-tab-tooltip");
        _text = new Label();
        var icon = WGFontAwesome.Label("layer-group", 11);
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children = { icon, _text },
        });
    }

    public void SetCount(int count)
    {
        var text = Loc.GetString("wg-within-reach-tab", ("count", count));
        if (_text.Text != text)
            _text.Text = text;
    }
}
