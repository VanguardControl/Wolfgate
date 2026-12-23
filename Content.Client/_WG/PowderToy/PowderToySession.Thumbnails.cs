using Content.Client._WG.PowderToy.Engine;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

public sealed partial class PowderToySession
{
    private const int Shrink = 4;
    public const int ThumbnailWidth = Width / Shrink;
    public const int ThumbnailHeight = Height / Shrink;

    // Fire and glows build up over several frames.
    private const int GlowPasses = 8;

    private static readonly int Views = Enum.GetValues<PowderView>().Length;

    private readonly Rgba32[] _thumbnail = new Rgba32[ThumbnailWidth * ThumbnailHeight];
    private readonly Rgba32[]?[] _thumbnails = new Rgba32[Views][];
    private readonly int[] _thumbnailVersions = new int[Views];
    private PowderRenderer? _thumbnailRenderer;
    private int _thumbnailView;
    private int _thumbnailPass;

    /// <summary>Whether to keep a small picture of every view up to date.</summary>
    public bool Thumbnails;

    /// <summary>Copies a view's small picture if it is newer than the one already seen. Returns its version.</summary>
    public int TakeThumbnail(PowderView view, int seen, Rgba32[] into)
    {
        lock (_lock)
        {
            var version = _thumbnailVersions[(int) view];
            if (version != seen && _thumbnails[(int) view] is { } pixels)
                Array.Copy(pixels, into, pixels.Length);

            return version;
        }
    }

    /// <summary>Does one pass of one view, so that fourteen views don't hold up the picture.</summary>
    private void DrawThumbnail(PowderSimulation sim)
    {
        var view = (PowderView) _thumbnailView;
        _thumbnailRenderer ??= new PowderRenderer();
        _thumbnailRenderer.View = view;
        _thumbnailRenderer.Render(sim);
        _thumbnailPass++;
        if (view is PowderView.Fire or PowderView.Blob or PowderView.Fancy && _thumbnailPass < GlowPasses)
            return;

        ShrinkTo(_thumbnailRenderer.Pixels, _thumbnail);
        lock (_lock)
        {
            var pixels = _thumbnails[_thumbnailView] ??= new Rgba32[_thumbnail.Length];
            Array.Copy(_thumbnail, pixels, pixels.Length);
            _thumbnailVersions[_thumbnailView]++;
        }

        _thumbnailPass = 0;
        _thumbnailView = (_thumbnailView + 1) % Views;
    }

    private static void ShrinkTo(Rgba32[] from, Rgba32[] to)
    {
        for (var y = 0; y < ThumbnailHeight; y++)
        {
            for (var x = 0; x < ThumbnailWidth; x++)
            {
                // Halfway between the average and the brightest, so that lone particles don't fade away.
                int red = 0, green = 0, blue = 0, topRed = 0, topGreen = 0, topBlue = 0;
                for (var i = 0; i < Shrink * Shrink; i++)
                {
                    var pixel = from[(y * Shrink + i / Shrink) * Width + x * Shrink + i % Shrink];
                    red += pixel.R;
                    green += pixel.G;
                    blue += pixel.B;
                    topRed = Math.Max(topRed, pixel.R);
                    topGreen = Math.Max(topGreen, pixel.G);
                    topBlue = Math.Max(topBlue, pixel.B);
                }

                const int count = Shrink * Shrink;
                to[y * ThumbnailWidth + x] = new Rgba32((byte) ((red / count + topRed) / 2),
                    (byte) ((green / count + topGreen) / 2), (byte) ((blue / count + topBlue) / 2), 255);
            }
        }
    }
}