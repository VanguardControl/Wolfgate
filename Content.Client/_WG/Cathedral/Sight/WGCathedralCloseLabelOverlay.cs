using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Writes over the head of whoever in the close the cursor is on who they are.</summary>
public sealed partial class WGCathedralCloseLabelOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly WGCathedralCloseSystem _close;
    private readonly Font _font;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGCathedralCloseLabelOverlay(WGCathedralCloseSystem close)
    {
        IoCManager.InjectDependencies(this);
        _close = close;
        _font = _resources.NotoStack(variation: "Bold", size: 10);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args) => _close.Label != null;

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_close.Label is not { } label)
            return;

        var scale = _ui.RootControl.UIScale;
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var at = (_eye.WorldToScreen(label.At) - args.ScreenHandle.GetDimensions(_font, label.Text, scale) * new Vector2(0.5f, 1f)).Rounded();
        args.ScreenHandle.DrawString(_font, at + Vector2.One, label.Text, scale, Color.Black);
        args.ScreenHandle.DrawString(_font, at, label.Text, scale, skin.Text);
    }
}
