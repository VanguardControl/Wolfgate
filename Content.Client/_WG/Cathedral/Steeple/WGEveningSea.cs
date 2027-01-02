using Content.Client._WG.Cathedral.Sight;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>The sea in the evening, a tile at a time, with a slow swell going over it.</summary>
public sealed class WGEveningSea
{
    private const int Frames = 33;

    /// <summary>Frames of the water in a second, and how much darker it is between two swells.</summary>
    private const float Rate = 10f, Swell = 0.2f;

    private readonly WGQuads _quads = new();
    private readonly Texture _water;

    public WGEveningSea(IResourceCache cache)
    {
        _water = cache.GetResource<TextureResource>("/Textures/_WG/Cathedral/Sung/evening_sea.png").Texture;
    }

    /// <summary>Which picture of the water it is time for.</summary>
    public static int Frame(float seconds) => (int) (seconds * Rate) % Frames;

    /// <summary>Draws it over so many tiles of the frame that the handle has, darker by a share for each tile up.</summary>
    public void Draw(DrawingHandleWorld handle, Box2i tiles, TimeSpan now, float alpha, float bright, float darker)
    {
        var seconds = (float) now.TotalSeconds;
        var frame = Frame(seconds);
        // A hair inside the frame, or the one beside it is seen along the edges.
        var part = new Box2((frame + 0.002f) / Frames, 0.002f, (frame + 0.998f) / Frames, 0.998f);
        for (var x = tiles.Left; x < tiles.Right; x++)
        for (var y = tiles.Bottom; y < tiles.Top; y++)
        {
            _quads.Add(handle, _water, Box2.FromDimensions(x, y, 1f, 1f), part, At(x, y), At(x + 1, y), At(x + 1, y + 1), At(x, y + 1));
        }

        _quads.Flush(handle, _water);

        Color At(int x, int y)
        {
            var swell = MathF.Sin(x * 0.42f + y * 0.9f + seconds * 0.5f) * MathF.Sin(x * 0.13f - y * 0.31f + seconds * 0.23f + 1.3f);
            var light = bright * (1f - Swell + Swell * swell) * Math.Max(0f, 1f - darker * (y - tiles.Bottom));
            return new Color(light, light, light, alpha);
        }
    }
}
