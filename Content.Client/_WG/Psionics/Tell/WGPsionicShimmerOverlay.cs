using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Tell;

/// <summary>The hex shimmer in a psion's colour on whatever a power touched: a ring of hexes that opens and fades.</summary>
public sealed partial class WGPsionicShimmerOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<Shimmer> _shimmers = new();
    private readonly Vector2[] _corners = new Vector2[6];

    /// <summary>True with reduced motion: the hexes fade without opening.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicShimmerOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    public void Add(MapCoordinates at, Color colour, float radius, float seconds, WGShimmerShape shape)
    {
        if (at.MapId == MapId.Nullspace || seconds <= 0f)
            return;

        // Several domes catching a burst can land dozens of impacts before the next draw.
        if (_shimmers.Count >= 96)
            _shimmers.RemoveAt(0);
        _shimmers.Add(new Shimmer(at, colour, radius, _timing.RealTime, seconds, shape));
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var now = _timing.RealTime;
        _shimmers.RemoveAll(s => (now - s.Start).TotalSeconds >= s.Seconds);
        return _shimmers.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.RealTime;
        foreach (var shimmer in _shimmers)
        {
            if (shimmer.At.MapId != args.MapId || !args.WorldAABB.Enlarged(shimmer.Radius).Contains(shimmer.At.Position))
                continue;

            var t = Math.Clamp((float) (now - shimmer.Start).TotalSeconds / shimmer.Seconds, 0f, 1f);
            var open = Still ? 1f : 0.55f + 0.45f * (1f - (1f - t) * (1f - t));
            var fade = (1f - t) * (1f - t);
            DrawHex(handle, shimmer.At.Position, shimmer.Radius * open, shimmer.Colour.WithAlpha(0.9f * fade));
            if (shimmer.Shape == WGShimmerShape.Hex)
                DrawHex(handle, shimmer.At.Position, shimmer.Radius * open * 0.62f, shimmer.Colour.WithAlpha(0.45f * fade));
            else
                DrawMark(handle, shimmer, Still ? 0.5f : t, 1f - t * t);
        }
    }

    private void DrawHex(DrawingHandleWorld handle, Vector2 centre, float radius, Color colour)
    {
        for (var i = 0; i < 6; i++)
        {
            var angle = MathF.PI / 2f + i * MathF.PI / 3f;
            _corners[i] = centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
        }

        for (var i = 0; i < 6; i++)
        {
            handle.DrawLine(_corners[i], _corners[(i + 1) % 6], colour);
        }
    }

    /// <summary>Each figure keeps its silhouette in reduced motion. The original hex still sets the outer reach.</summary>
    private void DrawMark(DrawingHandleWorld handle, Shimmer mark, float time, float fade)
    {
        var centre = mark.At.Position;
        var r = mark.Radius;
        var ink = Color.InterpolateBetween(mark.Colour, Color.White, 0.24f).WithAlpha(0.88f * fade);
        var dim = mark.Colour.WithAlpha(0.52f * fade);
        var travel = 1f - (1f - time) * (1f - time);
        var x = Vector2.UnitX * r;
        var y = Vector2.UnitY * r;
        switch (mark.Shape)
        {
            case WGShimmerShape.Hush:
                // A closing iris. The unbroken circle remains when the room goes quiet.
                handle.DrawCircle(centre, r * (0.72f - 0.42f * travel), ink, false);
                handle.DrawCircle(centre, r * (0.51f - 0.36f * travel), dim, false);
                handle.DrawLine(centre - x * 0.11f, centre + x * 0.11f, ink);
                break;
            case WGShimmerShape.Null:
                // A circuit opening at three contacts.
                for (var side = -1; side <= 1; side += 2)
                for (var row = -1; row <= 1; row++)
                {
                    var lead = x * side;
                    var outer = centre + lead * 0.65f + y * row * 0.43f;
                    var joint = centre + lead * 0.45f + y * row * 0.23f;
                    var tip = centre + lead * (0.04f + 0.27f * travel) + y * row * 0.23f;
                    handle.DrawLine(outer, joint, dim);
                    handle.DrawLine(joint, tip, ink);
                    handle.DrawCircle(tip, r * 0.045f, ink);
                }
                break;
            case WGShimmerShape.Stasis:
                // Six nodes lock together and hold.
                var size = r * (0.72f - 0.18f * Math.Min(1f, time * 5f));
                DrawHex(handle, centre, size, ink);
                for (var i = 0; i < 6; i++)
                {
                    handle.DrawLine(_corners[i], _corners[(i + 2) % 6], dim);
                    handle.DrawCircle(_corners[i], r * 0.054f, ink);
                }
                break;
            case WGShimmerShape.Fold:
                // Two apertures opening on the same narrow throat.
                for (var side = -1; side <= 1; side += 2)
                {
                    var lip = centre + y * side * (0.32f + 0.31f * travel);
                    var width = x * (0.56f - 0.2f * travel);
                    handle.DrawLine(lip - width, lip + width, ink);
                    for (var thread = -1; thread <= 1; thread++)
                        handle.DrawLine(lip + width * thread, centre + x * (thread * 0.06f), thread == 0 ? dim : ink);
                }
                handle.DrawCircle(centre, r * 0.09f, ink);
                break;
            case WGShimmerShape.Echo:
                // Two sources, the second answering just behind the first.
                for (var side = -1; side <= 1; side += 2)
                {
                    var source = centre + x * side * 0.24f;
                    var answer = Math.Clamp((time - (side > 0 ? 0.15f : 0f)) * 1.2f, 0f, 1f);
                    handle.DrawCircle(source, r * 0.065f, ink);
                    handle.DrawCircle(source, r * (0.17f + 0.33f * answer), ink, false);
                    handle.DrawCircle(source, r * (0.28f + 0.33f * answer), dim, false);
                }
                break;
            case WGShimmerShape.Mend:
                // A parting drawn shut, one stitch after another.
                var gap = x * (0.03f + 0.19f * (1f - travel));
                for (var side = -1; side <= 1; side += 2)
                {
                    handle.DrawLine(centre - y * 0.62f, centre - y * 0.22f + gap * side, dim);
                    handle.DrawLine(centre - y * 0.22f + gap * side, centre + y * 0.22f + gap * side, dim);
                    handle.DrawLine(centre + y * 0.22f + gap * side, centre + y * 0.62f, dim);
                }
                for (var row = 0; row < 4; row++)
                {
                    var from = centre - x * 0.3f + y * (row * 0.27f - 0.45f);
                    handle.DrawLine(from, from + (x * 0.6f + y * 0.1f) * Math.Clamp(travel * 2.4f - row * 0.35f, 0f, 1f), ink);
                }
                break;
        }
    }

    private readonly record struct Shimmer(MapCoordinates At, Color Colour, float Radius, TimeSpan Start, float Seconds, WGShimmerShape Shape);
}
