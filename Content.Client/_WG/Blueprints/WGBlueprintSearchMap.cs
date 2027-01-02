using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Blueprints;

/// <summary>A hunt's site as a square of squares, those that decoding arrays have ruled out crossed.</summary>
public sealed class WGBlueprintSearchMap : Control
{
    private readonly WolfgateSkin _skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));
    private readonly HashSet<int> _ruledOut = new();

    public void SetRuledOut(List<int> squares)
    {
        _ruledOut.Clear();
        _ruledOut.UnionWith(squares);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        const int side = WGBlueprintRules.SearchSide;
        var open = _skin.Spectrum[^1];
        var crossed = _skin.TextMuted.WithAlpha(0.6f);
        var size = MathF.Min(PixelWidth, PixelHeight);
        var square = size / side;
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, new Vector2(size, size)), _skin.Ink);
        for (var y = 0; y < side; y++)
        for (var x = 0; x < side; x++)
        {
            // Squares count from the bottom left, the screen from the top left.
            var box = UIBox2.FromDimensions(new Vector2(x * square + 1, (side - 1 - y) * square + 1), new Vector2(square - 2, square - 2));
            if (_ruledOut.Contains(y * side + x))
            {
                handle.DrawLine(box.TopLeft, box.BottomRight, crossed);
                handle.DrawLine(box.TopRight, box.BottomLeft, crossed);
                handle.DrawRect(box, crossed, false);
                continue;
            }

            handle.DrawRect(box, open.WithAlpha(0.35f));
            handle.DrawRect(box, open, false);
        }
    }
}
