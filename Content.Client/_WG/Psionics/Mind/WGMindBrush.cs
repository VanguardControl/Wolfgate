using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>
/// Draws in the mind's own space: whole game pixels, x to the right and y down from the picture's top left corner.
/// Dots are gathered up and drawn together.
/// </summary>
public sealed class WGMindBrush
{
    private const int Most = 1200;

    private readonly DrawVertexUV2DColor[] _dots = new DrawVertexUV2DColor[Most * 6];
    private DrawingHandleWorld _handle = default!;
    private Matrix3x2 _down;
    private Matrix3x2 _up;
    private int _count;

    /// <summary>How far noise pulls each line of the picture sideways. Null when it is quiet enough.</summary>
    public float Loud;
    public float Time;

    /// <summary>Nothing faint is drawn in here: the words are.</summary>
    public UIBox2 Words;

    /// <param name="space">From mind pixels to the world.</param>
    public void Begin(DrawingHandleWorld handle, Matrix3x2 space)
    {
        _handle = handle;
        _down = space;
        _up = Matrix3x2.CreateScale(1f, -1f) * space;
        _count = 0;
    }

    /// <summary>One flat square, a pixel across unless told otherwise. The colour is linear; see <see cref="Ink"/>.</summary>
    public void Dot(float x, float y, Color colour, float alpha = 1f, int size = 1)
    {
        if (alpha <= 0.01f)
            return;

        if (_count + 6 > _dots.Length)
            Flush();

        // Light adds up in linear space, where a faint dot looks brighter than it should.
        colour.A = Math.Min(1f, alpha * alpha);
        y = MathF.Floor(y);
        x = MathF.Floor(x) + Pull(y);
        var a = new DrawVertexUV2DColor(new Vector2(x, y), new Vector2(0.5f), colour);
        var b = new DrawVertexUV2DColor(new Vector2(x + size, y), new Vector2(0.5f), colour);
        var c = new DrawVertexUV2DColor(new Vector2(x + size, y + size), new Vector2(0.5f), colour);
        var d = new DrawVertexUV2DColor(new Vector2(x, y + size), new Vector2(0.5f), colour);
        _dots[_count++] = a;
        _dots[_count++] = b;
        _dots[_count++] = c;
        _dots[_count++] = a;
        _dots[_count++] = c;
        _dots[_count++] = d;
    }

    /// <summary>A flat rectangle. Its alpha is taken as it is.</summary>
    public void Box(float x, float y, float wide, float tall, Color colour, float alpha = 1f)
    {
        if (alpha <= 0.01f || wide <= 0f || tall <= 0f)
            return;

        if (_count + 6 > _dots.Length)
            Flush();

        colour.A = Math.Min(1f, alpha);
        var a = new DrawVertexUV2DColor(new Vector2(x, y), new Vector2(0.5f), colour);
        var b = new DrawVertexUV2DColor(new Vector2(x + wide, y), new Vector2(0.5f), colour);
        var c = new DrawVertexUV2DColor(new Vector2(x + wide, y + tall), new Vector2(0.5f), colour);
        var d = new DrawVertexUV2DColor(new Vector2(x, y + tall), new Vector2(0.5f), colour);
        _dots[_count++] = a;
        _dots[_count++] = b;
        _dots[_count++] = c;
        _dots[_count++] = a;
        _dots[_count++] = c;
        _dots[_count++] = d;
    }

    /// <summary>A dot that keeps clear of the words.</summary>
    public void Faint(float x, float y, Color colour, float alpha = 1f, int size = 1)
    {
        if (x < Words.Left || x > Words.Right || y < Words.Top || y > Words.Bottom)
            Dot(x, y, colour, alpha, size);
    }

    /// <summary>A power's sign, by its middle.</summary>
    public void Sign(Texture texture, Vector2 at, Color colour, float alpha)
    {
        Flush();
        _handle.SetTransform(_up);
        var x = MathF.Round(at.X - texture.Width / 2f) + Pull(MathF.Floor(at.Y));
        var y = MathF.Round(at.Y - texture.Height / 2f);
        _handle.DrawTextureRect(texture, new Box2(x, -y - texture.Height, x + texture.Width, -y), colour.WithAlpha(Math.Min(1f, alpha * alpha)));
    }

    public void Flush()
    {
        if (_count == 0)
            return;

        _handle.SetTransform(_down);
        _handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _dots.AsSpan(0, _count));
        _count = 0;
    }

    public void End()
    {
        Flush();
        _handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>A colour as <see cref="Dot"/> wants it.</summary>
    public static Color Ink(Color colour) => Color.FromSrgb(colour);

    private float Pull(float y)
    {
        if (Loud <= 0f)
            return 0f;

        var pull = (MathF.Sin(y * 0.13f + Time * 7f) + MathF.Sin(y * 0.041f - Time * 3.1f)) * 1.5f;
        if (MathF.Sin(Time * 2.3f + y * 0.008f) > 0.93f)
            pull += 5f;
        return MathF.Floor(pull * Loud + 0.5f);
    }
}
