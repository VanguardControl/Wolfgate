using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Shortband;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._WG.Shortband;

/// <summary>Shows a shortband transmission's recorded origin on hover or inline.</summary>
public sealed partial class WGShortbandLinkTag : IMarkupTagHandler
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public const string StyleClass = "WGShortbandOrigin";
    public const string FadeAttribute = "wgfadealpha";

    public string Name => WGShortbandOrigin.Tag;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var payload) || !WGShortbandOrigin.TryRead(payload, out var origin))
            return false;

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var grid = origin ?? Loc.GetString("wg-shortband-origin-unknown");
        var label = new Label
        {
            Text = _cfg.GetCVar(WGShortbandCVars.ShowOrigin)
                ? Loc.GetString("wg-shortband-origin-inline", ("origin", grid))
                : Loc.GetString("wg-shortband-link"),
            ToolTip = Loc.GetString("wg-shortband-origin-tooltip", ("origin", grid)),
            FontColorOverride = skin.AccentDim,
            MouseFilter = Control.MouseFilterMode.Stop,
            StyleClasses = { StyleClass },
        };
        if (node.Attributes.TryGetValue(FadeAttribute, out var fade) && fade.TryGetColor(out var color))
            label.Modulate = Color.White.WithAlpha(color.Value.A);

        label.OnMouseEntered += _ => label.FontColorOverride = skin.Accent;
        label.OnMouseExited += _ => label.FontColorOverride = skin.AccentDim;
        control = label;
        return true;
    }
}
