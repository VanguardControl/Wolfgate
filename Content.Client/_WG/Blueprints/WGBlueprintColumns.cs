using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Blueprints;

/// <summary>
/// Two children side by side, the first with three fifths of the width whatever is in them. A row that stretches its
/// children would widen the second as it fills and move the first.
/// </summary>
public sealed class WGBlueprintColumns : Container
{
    private const float FirstShare = 0.6f;
    private const float Gap = 8f;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = 0f;
        for (var i = 0; i < ChildCount; i++)
        {
            var child = GetChild(i);
            child.Measure(new Vector2(Column(i, availableSize.X).Width, availableSize.Y));
            height = MathF.Max(height, child.DesiredSize.Y);
        }

        return new Vector2(0, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        for (var i = 0; i < ChildCount; i++)
        {
            var (left, width) = Column(i, finalSize.X);
            GetChild(i).Arrange(UIBox2.FromDimensions(new Vector2(left, 0), new Vector2(width, finalSize.Y)));
        }

        return finalSize;
    }

    private static (float Left, float Width) Column(int index, float total)
    {
        var first = MathF.Max(0, total - Gap) * FirstShare;
        return index == 0 ? (0, first) : (first + Gap, MathF.Max(0, total - Gap - first));
    }
}
