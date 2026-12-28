using System.Numerics;
using Content.Shared._WG.Blueprints;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Blueprints;

/// <summary>A hunt's site as a square of squares, those that decoding arrays have ruled out crossed.</summary>
public sealed class WGBlueprintSearchMap : Control
{
    private static readonly Color Ground = Color.FromHex("#1a1a20");
    private static readonly Color Open = Color.FromHex("#d070ff").WithAlpha(0.35f);
    private static readonly Color OpenEdge = Color.FromHex("#d070ff");
    private static readonly Color RuledOut = Color.FromHex("#8a8a92").WithAlpha(0.6f);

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
        var size = MathF.Min(PixelWidth, PixelHeight);
        var square = size / side;
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, new Vector2(size, size)), Ground);
        for (var y = 0; y < side; y++)
        for (var x = 0; x < side; x++)
        {
            // Squares count from the bottom left, the screen from the top left.
            var box = UIBox2.FromDimensions(new Vector2(x * square + 1, (side - 1 - y) * square + 1), new Vector2(square - 2, square - 2));
            if (_ruledOut.Contains(y * side + x))
            {
                handle.DrawLine(box.TopLeft, box.BottomRight, RuledOut);
                handle.DrawLine(box.TopRight, box.BottomLeft, RuledOut);
                handle.DrawRect(box, RuledOut, false);
                continue;
            }

            handle.DrawRect(box, Open);
            handle.DrawRect(box, OpenEdge, false);
        }
    }
}
