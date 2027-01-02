using System.Numerics;
using Content.Shared._WG.Psionics.Heat;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Heat;

/// <summary>
/// Heat in the open: a glowing hex over whoever carries some, with sparks coming off it, and a string of sparks wherever it
/// crosses. More heat is larger, paler and livelier.
/// </summary>
public sealed partial class WGPsionicHeatOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly Color Deep = Color.FromHex("#e2451c");
    private static readonly Color Ember = Color.FromHex("#ff8a35");
    private static readonly Color Pale = Color.FromHex("#ffe6ad");
    private const float Pixel = 1f / EyeManager.PixelsPerMeter;

    /// <summary>How long a spark takes to rise and go out, in seconds.</summary>
    private const float SparkSeconds = 0.9f;

    private readonly SharedTransformSystem _transform;
    private readonly WGPsionicHeatVisualsSystem _heat;
    private readonly Vector2[] _hex = new Vector2[7];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public WGPsionicHeatOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entMan.System<SharedTransformSystem>();
        _heat = _entMan.System<WGPsionicHeatVisualsSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var up = -(args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        var time = still ? 0f : (float) (_timing.RealTime.TotalSeconds % 3600.0);

        var query = _entMan.EntityQueryEnumerator<WGPsionicCarriedHeatComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out _, out var carried, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId || !sprite.Visible || sprite.ContainerOccluded)
                continue;

            Carried(handle, _transform.GetWorldPosition(xform), up, WGPsionicHeatVisualsSystem.ShareOf(carried.Joules), time);
        }

        foreach (var stream in _heat.Streams)
        {
            var from = _transform.ToMapCoordinates(stream.From);
            var to = _transform.ToMapCoordinates(stream.To);
            if (from.MapId != args.MapId || to.MapId != args.MapId)
                continue;

            var t = (float) (_timing.RealTime - stream.Start).TotalSeconds / WGPsionicHeatVisualsSystem.Crossing;
            Crossing(handle, from.Position, to.Position - from.Position, up, stream.Share, t, still);
        }
    }

    private void Carried(DrawingHandleWorld handle, Vector2 body, Angle up, float share, float time)
    {
        var beat = 0.9f + 0.1f * MathF.Sin(time * 5f);
        var radius = MathF.Round(4f + 3f * share);
        var middle = new Vector2(0f, 27f);
        for (var i = 4; i >= 1; i--)
        {
            handle.DrawCircle(body + up.RotateVec(middle * Pixel), (radius + i * 2.5f) * Pixel, Ember.WithAlpha(0.07f * beat));
        }

        Hex(handle, body, up, middle, radius, Deep.WithAlpha(0.75f));
        Hex(handle, body, up, middle, radius - 2f, Color.InterpolateBetween(Ember, Pale, share * beat));

        var sparks = 3 + (int) MathF.Round(share * 5f);
        for (var i = 0; i < sparks; i++)
        {
            // Each one keeps its own column and its own moment.
            var age = (time / SparkSeconds + i * 0.618f) % 1f;
            var column = (i * 0.618f % 1f - 0.5f) * 2f * radius;
            var at = middle + new Vector2(column + MathF.Sin(age * 6f + i) * 1.2f, radius * 0.4f + age * (8f + 6f * share));
            Spark(handle, body, up, at, age < 0.45f ? 2f : 1f, Color.InterpolateBetween(Pale, Deep, age).WithAlpha(1f - age * age));
        }
    }

    private void Crossing(DrawingHandleWorld handle, Vector2 from, Vector2 way, Angle up, float share, float t, bool still)
    {
        var side = new Vector2(-way.Y, way.X) * 0.1f;
        var count = 10 + (int) MathF.Round(share * 14f);
        for (var i = 0; i < count; i++)
        {
            // Each sets off a little after the one before it.
            var along = still ? (i + 0.5f) / count : t * 1.6f - 0.6f * i / count;
            if (along is < 0f or > 1f)
                continue;

            var bow = MathF.Sin(along * MathF.PI) * MathF.Sin(i * 2.4f);
            var fade = still ? 1f - t : 1f;
            var at = from + way * along + side * bow;
            handle.DrawCircle(at, 4f * Pixel, Ember.WithAlpha(0.12f * fade));
            Spark(handle, at, up, Vector2.Zero, i % 3 == 0 ? 3f : 2f, Color.InterpolateBetween(Ember, Pale, i % 3 == 0 ? 0.9f : 0.3f).WithAlpha(fade));
        }
    }

    /// <summary>A square of whole pixels, upright to the viewer.</summary>
    private static void Spark(DrawingHandleWorld handle, Vector2 body, Angle up, Vector2 pixels, float size, Color colour)
    {
        var at = body + up.RotateVec(new Vector2(MathF.Round(pixels.X), MathF.Round(pixels.Y)) * Pixel);
        handle.DrawRect(new Box2Rotated(Box2.CenteredAround(at, new Vector2(size * Pixel)), up, at), colour);
    }

    private void Hex(DrawingHandleWorld handle, Vector2 body, Angle up, Vector2 middle, float radius, Color colour)
    {
        for (var i = 0; i < _hex.Length; i++)
        {
            var turn = MathF.PI / 6f + MathF.PI / 3f * i;
            _hex[i] = body + up.RotateVec((middle + new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * radius) * Pixel);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _hex, colour);
    }
}
