using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Draws squares of a texture with a colour of its own at each corner, many of them at once.</summary>
public sealed class WGQuads
{
    /// <summary>The most points that go to the card together.</summary>
    private const int Most = 4096;

    private readonly DrawVertexUV2DColor[] _points = new DrawVertexUV2DColor[Most];
    private int _count;

    /// <summary>Adds a square, its colours from the lower left corner round against the clock.</summary>
    public void Add(DrawingHandleWorld handle, Texture texture, Box2 at, Box2 part, Color lowerLeft, Color lowerRight, Color upperRight, Color upperLeft)
    {
        Add(handle, texture, at.BottomLeft, at.BottomRight, at.TopRight, at.TopLeft, part, lowerLeft, lowerRight, upperRight, upperLeft);
    }

    /// <summary>The same for four corners that needn't be square to each other.</summary>
    public void Add(DrawingHandleWorld handle, Texture texture, Vector2 lowerLeft, Vector2 lowerRight, Vector2 upperRight, Vector2 upperLeft, Box2 part,
        Color ofLowerLeft, Color ofLowerRight, Color ofUpperRight, Color ofUpperLeft)
    {
        if (_count + 6 > Most)
            Flush(handle, texture);

        var a = new DrawVertexUV2DColor(lowerLeft, part.BottomLeft, ofLowerLeft);
        var b = new DrawVertexUV2DColor(lowerRight, part.BottomRight, ofLowerRight);
        var c = new DrawVertexUV2DColor(upperRight, part.TopRight, ofUpperRight);
        var d = new DrawVertexUV2DColor(upperLeft, part.TopLeft, ofUpperLeft);
        (_points[_count++], _points[_count++], _points[_count++]) = (a, b, c);
        (_points[_count++], _points[_count++], _points[_count++]) = (a, c, d);
    }

    /// <summary>Draws what has been added since the last time.</summary>
    public void Flush(DrawingHandleWorld handle, Texture texture)
    {
        if (_count == 0)
            return;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, texture, new ReadOnlySpan<DrawVertexUV2DColor>(_points, 0, _count));
        _count = 0;
    }
}
