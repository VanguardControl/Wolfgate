using System.Numerics;
using Content.Shared._WG.Psionics.Keystones;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Keystones;

/// <summary>
/// The Lance: a wide beam from the psion's hands to where the trace ended. A white core in a soft glow of their colour, two
/// strands wound about it, pulses running down it, and a burst of light where it strikes.
/// </summary>
public sealed partial class WGPsionicLanceOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly Color White = Color.FromHex("#F4FAFF");

    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _unshaded;
    private readonly DrawVertexUV2DColor[] _strip = new DrawVertexUV2DColor[12];
    private readonly DrawVertexUV2DColor[] _fan = new DrawVertexUV2DColor[3 * Around];
    private readonly Dictionary<EntityUid, TimeSpan> _since = new();
    private readonly List<EntityUid> _over = new();

    /// <summary>How far before the psion the beam starts, and how far above the middle of them, in tiles.</summary>
    private const float Reach = 0.42f;
    private const float Raise = 0.08f;

    /// <summary>Half the width of the glow, of the body of the beam and of its core, in tiles.</summary>
    private const float Glow = 0.62f;
    private const float Body = 0.34f;
    private const float Core = 0.13f;

    /// <summary>How long it takes to open out to its full width.</summary>
    private static readonly TimeSpan Opens = TimeSpan.FromSeconds(0.22);

    private const int Around = 20;

    /// <summary>True with reduced motion: no flicker, nothing runs or turns.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicLanceOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entMan.System<SharedTransformSystem>();
        _unshaded = _proto.Index(Unshaded).Instance();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var up = (-(args.Viewport.Eye?.Rotation ?? Angle.Zero)).RotateVec(new Vector2(0f, Raise));
        var now = _timing.RealTime;
        var time = Still ? 0f : (float) now.TotalSeconds;
        handle.UseShader(_unshaded);
        var query = _entMan.EntityQueryEnumerator<WGPsionicLanceBeamComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beam, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            _since.TryAdd(uid, now);
            var at = _transform.GetWorldPosition(xform);
            var delta = beam.End - at;
            var length = delta.Length();
            if (length <= Reach + 0.05f)
                continue;

            var dir = delta / length;
            var open = Still ? 1f : Math.Clamp((float) ((now - _since[uid]) / Opens), 0f, 1f);
            open = 1f - (1f - open) * (1f - open);
            var flicker = Still ? 1f : 0.93f + 0.07f * MathF.Sin(time * 41f + uid.Id) * MathF.Sin(time * 17f);
            Beam(handle, at + dir * Reach + up, beam.End, beam.Colour, open * flicker, time);
        }

        foreach (var uid in _since.Keys)
        {
            if (!_entMan.HasComponent<WGPsionicLanceBeamComponent>(uid))
                _over.Add(uid);
        }

        foreach (var uid in _over)
        {
            _since.Remove(uid);
        }

        _over.Clear();
        handle.UseShader(null);
    }

    private void Beam(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color colour, float width, float time)
    {
        var way = to - from;
        var length = way.Length();
        if (length < 0.05f)
            return;

        var dir = way / length;
        var side = new Vector2(-dir.Y, dir.X);
        var bright = Color.InterpolateBetween(colour, White, 0.45f);
        Strip(handle, from, to, side, Glow * width, colour.WithAlpha(0.42f), colour.WithAlpha(0f));
        Strip(handle, from, to, side, Body * width, bright.WithAlpha(0.85f), colour.WithAlpha(0.12f));

        // Pulses run from the hands to the far end.
        for (var d = time * 9f % 1.6f; d < length; d += 1.6f)
        {
            var near = from + dir * d;
            var far = from + dir * Math.Min(length, d + 0.55f);
            Strip(handle, near, far, side, Body * 1.25f * width, White.WithAlpha(0.35f), bright.WithAlpha(0f));
        }

        Strands(handle, from, dir, side, length, bright, width, time);
        Strip(handle, from, to, side, Core * width, White, White.WithAlpha(0.55f));

        // A ball of light in the hands, and a bigger one where it strikes.
        Flare(handle, from, 0.42f * width, colour.WithAlpha(0.75f));
        Flare(handle, from, 0.2f * width, White);
        var beat = 1f + 0.12f * MathF.Sin(time * 23f);
        Flare(handle, to, 1.05f * width * beat, colour.WithAlpha(0.6f));
        Flare(handle, to, 0.5f * width * beat, bright.WithAlpha(0.95f));
        Flare(handle, to, 0.26f * width, White);
        Sparks(handle, to, dir, bright, width, time);
    }

    /// <summary>Two strands wound about the core, one passing in front as the other goes behind.</summary>
    private static void Strands(DrawingHandleWorld handle, Vector2 from, Vector2 dir, Vector2 side, float length, Color colour, float width, float time)
    {
        const float step = 0.12f;
        for (var strand = 0; strand < 2; strand++)
        {
            var phase = strand * MathF.PI - time * 16f;
            var last = from;
            for (var d = step; d < length; d += step)
            {
                var turn = d * 4.2f + phase;
                var next = from + dir * d + side * MathF.Sin(turn) * Body * 0.8f * width * Math.Min(1f, d * 2f);
                var tone = colour.WithAlpha(0.3f + 0.55f * (0.5f + 0.5f * MathF.Cos(turn)));
                handle.DrawLine(last, next, tone);
                handle.DrawLine(last + side * 0.018f, next + side * 0.018f, tone);
                last = next;
            }
        }
    }

    /// <summary>Splinters of light thrown back from where it strikes.</summary>
    private void Sparks(DrawingHandleWorld handle, Vector2 at, Vector2 dir, Color colour, float width, float time)
    {
        const int count = 9;
        for (var i = 0; i < count; i++)
        {
            var seed = i * 0.618f;
            var life = Still ? 0.5f : (time * 3.4f + seed * 7f) % 1f;
            var turn = Still ? 0f : MathF.Floor(time * 3.4f + seed * 7f) * 1.7f;
            var spread = MathF.Sin(seed * 40f + turn) * 1.25f;
            var way = new Angle(spread).RotateVec(-dir);
            var near = at + way * (0.15f + life * 0.9f) * width;
            var far = near + way * 0.28f * (1f - life * 0.6f);
            handle.DrawLine(near, far, colour.WithAlpha(1f - life));
        }
    }

    /// <summary>A strip that is brightest along its middle and fades to its edges.</summary>
    private void Strip(DrawingHandleWorld handle, Vector2 from, Vector2 to, Vector2 side, float half, Color middle, Color edge)
    {
        var inner = Color.FromSrgb(middle);
        var outer = Color.FromSrgb(edge);
        var reach = side * half;
        Quad(0, from, to, reach, inner, outer);
        Quad(6, from, to, -reach, inner, outer);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _strip);
    }

    private void Quad(int first, Vector2 from, Vector2 to, Vector2 reach, Color inner, Color outer)
    {
        _strip[first] = new DrawVertexUV2DColor(from, Vector2.Zero, inner);
        _strip[first + 1] = new DrawVertexUV2DColor(to, Vector2.Zero, inner);
        _strip[first + 2] = new DrawVertexUV2DColor(to + reach, Vector2.Zero, outer);
        _strip[first + 3] = _strip[first];
        _strip[first + 4] = _strip[first + 2];
        _strip[first + 5] = new DrawVertexUV2DColor(from + reach, Vector2.Zero, outer);
    }

    /// <summary>A round light that fades out to nothing.</summary>
    private void Flare(DrawingHandleWorld handle, Vector2 at, float radius, Color colour)
    {
        var middle = Color.FromSrgb(colour);
        var edge = Color.FromSrgb(colour.WithAlpha(0f));
        for (var i = 0; i < Around; i++)
        {
            _fan[i * 3] = new DrawVertexUV2DColor(at, Vector2.Zero, middle);
            _fan[i * 3 + 1] = new DrawVertexUV2DColor(at + new Angle(MathF.Tau * i / Around).ToVec() * radius, Vector2.Zero, edge);
            _fan[i * 3 + 2] = new DrawVertexUV2DColor(at + new Angle(MathF.Tau * (i + 1) / Around).ToVec() * radius, Vector2.Zero, edge);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _fan);
    }
}
