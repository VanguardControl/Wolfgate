using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._Goobstation.Research;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Goobstation.Research.UI;

/// <summary>Lets the Codex window change a node's state in place, and shows the state as an icon beside the border colour.</summary>
public sealed partial class FancyResearchConsoleItem
{
    private Label? _wgIcon;

    /// <summary>Gives the node a state's border colour and icon.</summary>
    public void WGSetState(ResearchAvailability availability, Color border, string icon)
    {
        if (_wgIcon == null)
        {
            _wgIcon = new Label { MouseFilter = MouseFilterMode.Ignore, FontColorShadowOverride = Color.Black, ShadowOffsetXOverride = 1, ShadowOffsetYOverride = 1 };
            AddChild(_wgIcon);
            SetPosition(_wgIcon, new Vector2(46, 45));
        }
        else if (Availability == availability && BorderColor == border)
        {
            return;
        }

        Availability = availability;
        BorderColor = border;
        WGFontAwesome.SetIcon(_wgIcon, icon, 10);
        _wgIcon.FontColorOverride = Color.InterpolateBetween(border, Color.White, 0.35f);
        UpdateColor();
    }
}
