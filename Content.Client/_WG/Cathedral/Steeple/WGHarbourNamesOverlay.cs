using System.Numerics;
using Content.Client._WG.Cathedral.Sight;
using Content.Client.Stylesheets;
using Content.Shared._WG.Cathedral.Steeple;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>What is painted on the quay at each berth: the names of the lost, and yours where there is room.</summary>
public sealed partial class WGHarbourNamesOverlay : Overlay
{
    /// <summary>Tiles below the quay's edge that the names begin, and the widest that one may be.</summary>
    private const float Below = 0.3f, Widest = WGHarbourOverlay.Berth - 0.25f;

    private static readonly Color Paint = Color.FromHex("#f0dcba");

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly Font _font;
    private readonly WGSteepleSightSystem _sight;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGHarbourNamesOverlay(WGSteepleSightSystem sight)
    {
        IoCManager.InjectDependencies(this);
        _sight = sight;
        _font = _resources.NotoStack(variation: "Bold", size: 9);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args) => _sight.Harbour > 0.2f;

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        var alpha = (_sight.Harbour - 0.2f) / 0.8f;
        for (var i = 0; i < _sight.Ships.Count; i++)
        {
            Write(args.ScreenHandle, _sight.Ships[i], WGHarbourSightComponent.Berth(i), Paint.WithAlpha(alpha));
        }

        Write(args.ScreenHandle, _sight.Yours, 0, Color.White.WithAlpha(alpha));
    }

    private void Write(DrawingHandleScreen handle, string name, int berth, Color color)
    {
        var frame = WGEyeFrame.Of(_eyes.CurrentEye);
        var at = _eyes.WorldToScreen(Vector2.Transform(new Vector2(berth * WGHarbourOverlay.Berth, WGHarbourOverlay.Edge - Below), frame));
        var wide = (_eyes.WorldToScreen(Vector2.Transform(new Vector2(berth * WGHarbourOverlay.Berth + Widest, WGHarbourOverlay.Edge - Below), frame)) - at).Length();
        var scale = _ui.RootControl.UIScale;
        var line = 0;
        while (name.Length > 0 && line < 2)
        {
            var fits = Fits(handle, name, wide, scale);
            // What has no room on the second line is left off.
            var text = name[..fits].TrimEnd();
            name = name[fits..].TrimStart();
            var spot = (at + new Vector2(handle.GetDimensions(_font, text, scale).X * -0.5f, line * _font.GetLineHeight(scale))).Rounded();
            handle.DrawString(_font, spot + Vector2.One, text, scale, Color.Black.WithAlpha(color.A * 0.7f));
            handle.DrawString(_font, spot, text, scale, color);
            line++;
        }
    }

    /// <summary>How many letters of a name go on one line, whole words if it has any.</summary>
    private int Fits(DrawingHandleScreen handle, string name, float wide, float scale)
    {
        var fits = name.Length;
        while (fits > 1 && handle.GetDimensions(_font, name.AsSpan(0, fits), scale).X > wide)
        {
            var gap = name.LastIndexOf(' ', fits - 1);
            fits = gap > 0 ? gap : fits - 1;
        }

        return fits;
    }
}
