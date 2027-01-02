using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PersonalFiles.UI;

/// <summary>Lays its children out in two even columns, or in one where there isn't the room for two.</summary>
public sealed class WGFileColumns : Container
{
    private const float Gap = 14f;
    private const float RowGap = 8f;

    /// <summary>The least width a column needs before there are two.</summary>
    public float MinColumn = 230f;

    private bool TwoColumns(float width) => width >= MinColumn * 2 + Gap;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var two = TwoColumns(availableSize.X);
        var width = two && float.IsFinite(availableSize.X) ? (availableSize.X - Gap) / 2 : two ? MinColumn : availableSize.X;
        var height = 0f;
        var row = 0f;
        var widest = 0f;
        var index = 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            child.Measure(new Vector2(width, float.PositiveInfinity));
            widest = MathF.Max(widest, child.DesiredSize.X);
            row = MathF.Max(row, child.DesiredSize.Y);
            index++;
            if (two && index % 2 == 1)
                continue;

            height += row + RowGap;
            row = 0f;
        }

        if (row > 0f)
            height += row + RowGap;

        return new Vector2(two ? widest * 2 + Gap : widest, MathF.Max(0f, height - RowGap));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var two = TwoColumns(finalSize.X);
        var width = two ? (finalSize.X - Gap) / 2 : finalSize.X;
        var top = 0f;
        var row = 0f;
        var index = 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            var right = two && index % 2 == 1;
            row = MathF.Max(row, child.DesiredSize.Y);
            child.Arrange(UIBox2.FromDimensions(new Vector2(right ? width + Gap : 0f, top), new Vector2(width, child.DesiredSize.Y)));
            index++;
            if (two && !right)
                continue;

            top += row + RowGap;
            row = 0f;
        }

        return finalSize;
    }
}
