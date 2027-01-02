using System.Numerics;
using Content.Shared._WG.Psionics.Mend;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Mend;

/// <summary>
/// A Harbour: a ring of swell round its psion that no wave gets past, and slow quiet rings on the water inside. It rises as
/// it opens and thins out before it ends.
/// </summary>
public sealed partial class WGPsionicHarbourOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int Segments = 96;
    private const int Rings = 3;
    private const float OpenSeconds = 0.7f;
    private const float CloseSeconds = 2f;

    private readonly SharedTransformSystem _transform;
    private readonly Vector2[] _circle = new Vector2[Segments + 1];
    private readonly Vector2[] _fan = new Vector2[Segments + 2];

    /// <summary>True with reduced motion: the water lies still.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicHarbourOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entMan.System<SharedTransformSystem>();
        for (var i = 0; i <= Segments; i++)
        {
            var angle = MathF.Tau * i / Segments;
            _circle[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entMan.Count<WGPsionicHarbourComponent>() > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var time = Still ? 0f : (float) _timing.RealTime.TotalSeconds;
        var query = _entMan.EntityQueryEnumerator<WGPsionicHarbourComponent, TransformComponent>();
        while (query.MoveNext(out _, out var harbour, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var centre = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(harbour.Radius + 1f).Contains(centre))
                continue;

            var open = Math.Clamp((float) (now - harbour.Since).TotalSeconds / OpenSeconds, 0f, 1f);
            var alpha = open * Math.Clamp((float) (harbour.Until - now).TotalSeconds / CloseSeconds, 0f, 1f);
            if (alpha <= 0.01f)
                continue;

            var radius = harbour.Radius * (Still ? 1f : 1f - 0.35f * (1f - open) * (1f - open));
            var colour = harbour.Colour;
            Fill(handle, centre, radius, colour.WithAlpha(alpha * 0.06f));

            // The rim has to read at a glance: a step outside it, people die.
            Ring(handle, centre, radius, 0.07f, time * 1.3f, colour.WithAlpha(alpha * 0.8f));
            Ring(handle, centre, radius * 0.985f, 0.07f, time * 1.3f + 0.5f, colour.WithAlpha(alpha * 0.45f));
            Ring(handle, centre, radius * 0.95f, 0.05f, -time, colour.WithAlpha(alpha * 0.2f));
            for (var i = 0; i < Rings; i++)
            {
                var at = (i + 0.5f) / Rings + time * 0.05f;
                at -= MathF.Floor(at);
                Ring(handle, centre, radius * 0.9f * at, 0.03f, time + i * 2f, colour.WithAlpha(alpha * 0.3f * MathF.Sin(MathF.PI * at)));
            }
        }
    }

    /// <summary>A circle that sways by this much, in tiles, as water would.</summary>
    private void Ring(DrawingHandleWorld handle, Vector2 centre, float radius, float sway, float phase, Color colour)
    {
        var last = Vector2.Zero;
        for (var i = 0; i <= Segments; i++)
        {
            var angle = MathF.Tau * i / Segments;
            var next = centre + _circle[i] * (radius + sway * MathF.Sin(angle * 7f + phase) * MathF.Cos(angle * 3f - phase * 0.6f));
            if (i > 0)
                handle.DrawLine(last, next, colour);

            last = next;
        }
    }

    private void Fill(DrawingHandleWorld handle, Vector2 centre, float radius, Color colour)
    {
        _fan[0] = centre;
        for (var i = 0; i <= Segments; i++)
        {
            _fan[i + 1] = centre + _circle[i] * radius;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, colour);
    }
}
