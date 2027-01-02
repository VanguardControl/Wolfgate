using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// Two sides and a middle with the width that they leave. A row asks the middle for its size before the side after it, so
/// what wraps in there would ask for more than it gets.
/// </summary>
public sealed class StudioColumns : Control
{
    private readonly Control _left;
    private readonly Control _middle;
    private readonly Control _right;
    private readonly float _gap;

    public StudioColumns(Control left, Control middle, Control right, float gap)
    {
        _left = left;
        _middle = middle;
        _right = right;
        _gap = gap;
        AddChild(left);
        AddChild(middle);
        AddChild(right);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _left.Measure(availableSize);
        _right.Measure(new Vector2(MathF.Max(0, availableSize.X - _left.DesiredSize.X), availableSize.Y));
        var sides = _left.DesiredSize.X + _right.DesiredSize.X + _gap * 2;
        _middle.Measure(new Vector2(MathF.Max(0, availableSize.X - sides), availableSize.Y));
        var height = MathF.Max(_middle.DesiredSize.Y, MathF.Max(_left.DesiredSize.Y, _right.DesiredSize.Y));
        return new Vector2(sides + _middle.DesiredSize.X, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var left = _left.DesiredSize.X;
        var right = _right.DesiredSize.X;
        _left.Arrange(UIBox2.FromDimensions(0, 0, left, finalSize.Y));
        _middle.Arrange(UIBox2.FromDimensions(left + _gap, 0, MathF.Max(0, finalSize.X - left - right - _gap * 2), finalSize.Y));
        _right.Arrange(UIBox2.FromDimensions(finalSize.X - right, 0, right, finalSize.Y));
        return finalSize;
    }
}
