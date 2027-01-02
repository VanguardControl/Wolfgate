using System.Numerics;
using Content.Shared._WG.Psionics.Stasis;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Stasis;

/// <summary>Stasis in the world: Barrier's shell, Catch's ring, the held, the Stop dome, a Ward's panes and the rims of caught rounds.</summary>
public sealed partial class WGPsionicStasisOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly SharedTransformSystem _xforms;
    private readonly Vector2[] _corners = new Vector2[6];
    private readonly Vector2[] _quad = new Vector2[4];
    private readonly List<Vector2> _rims = new();

    /// <summary>True with reduced motion: nothing pulses, flickers or opens.</summary>
    public bool Still;

    /// <summary>The rims of caught rounds go under the rounds, everything else over the world.</summary>
    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.WorldSpaceBelowEntities;

    public WGPsionicStasisOverlay()
    {
        IoCManager.InjectDependencies(this);
        _xforms = _entMan.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var pulse = Still ? 1f : 0.85f + 0.15f * MathF.Sin((float) _timing.RealTime.TotalSeconds * 4f);
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
        {
            Rims(handle, args.MapId, pulse);
            return;
        }

        var domes = _entMan.EntityQueryEnumerator<WGPsionicStopFieldComponent, TransformComponent>();
        while (domes.MoveNext(out var uid, out var dome, out var xform))
        {
            if (xform.MapID != args.MapId || dome.Until <= now)
                continue;

            var open = Still ? 1f : Math.Clamp((float) (now - dome.Start).TotalSeconds / 0.35f, 0f, 1f);
            var centre = _xforms.GetWorldPosition(xform);
            var radius = dome.Radius * open;
            handle.DrawCircle(centre, radius, dome.Colour.WithAlpha(0.07f));
            Ring(handle, centre, radius, 0.22f, dome.Colour.WithAlpha(0.55f * pulse), 0, 0f);
        }

        var wards = _entMan.EntityQueryEnumerator<WGPsionicWardComponent, TransformComponent>();
        while (wards.MoveNext(out var uid, out var ward, out var xform))
        {
            if (xform.MapID != args.MapId || ward.Until <= now)
                continue;

            var (centre, rotation) = _xforms.GetWorldPositionRotation(xform);
            // It thins in its last few seconds.
            var left = Math.Clamp((float) (ward.Until - now).TotalSeconds / 5f, 0.35f, 1f);
            Pane(handle, centre, (rotation + (ward.Across ? Angle.Zero : Angle.FromDegrees(90))).ToVec(), ward.Colour, left * pulse);
        }

        var barriers = _entMan.EntityQueryEnumerator<WGPsionicBarrierComponent, TransformComponent>();
        while (barriers.MoveNext(out var uid, out var barrier, out var xform))
        {
            if (xform.MapID != args.MapId || barrier.Until <= now || barrier.Amount <= 0f)
                continue;

            var left = Math.Clamp(barrier.Amount / barrier.Max, 0f, 1f);
            // Cracking: fewer whole hexes the weaker it gets.
            var gap = left > 0.66f ? 0 : left > 0.33f ? 5 : 3;
            var centre = _xforms.GetWorldPosition(xform);
            handle.DrawCircle(centre, barrier.Radius, barrier.Colour.WithAlpha(0.05f + 0.06f * left));
            Ring(handle, centre, barrier.Radius, 0.15f, barrier.Colour.WithAlpha((0.3f + 0.5f * left) * pulse), gap,
                Still ? 0f : (float) _timing.RealTime.TotalSeconds * 0.3f);
        }

        var catches = _entMan.EntityQueryEnumerator<WGPsionicCatchComponent, TransformComponent>();
        while (catches.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapID != args.MapId || comp.Until <= now)
                continue;

            Ring(handle, _xforms.GetWorldPosition(xform), comp.Radius, 0.08f, comp.Colour.WithAlpha(0.35f * pulse), 2, 0f);
        }

        var held = _entMan.EntityQueryEnumerator<WGPsionicHeldComponent, TransformComponent>();
        while (held.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapID != args.MapId || comp.Until <= now)
                continue;

            var centre = _xforms.GetWorldPosition(xform);
            handle.DrawCircle(centre, comp.Radius, comp.Colour.WithAlpha(0.1f));
            Hex(handle, centre, comp.Radius, comp.Colour.WithAlpha(0.8f * pulse));
            Hex(handle, centre, comp.Radius * 0.8f, comp.Colour.WithAlpha(0.35f * pulse));
        }
    }

    /// <summary>A hex behind each caught round. Rounds that hang close together share one, or the light would bury them.</summary>
    private void Rims(DrawingHandleWorld handle, MapId map, float pulse)
    {
        _rims.Clear();
        var caught = _entMan.EntityQueryEnumerator<WGPsionicCaughtComponent, TransformComponent>();
        while (caught.MoveNext(out _, out var comp, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var centre = _xforms.GetWorldPosition(xform);
            if (Shared(centre))
                continue;

            _rims.Add(centre);
            Hex(handle, centre, 0.2f, comp.Colour.WithAlpha(0.85f * pulse));
            handle.DrawCircle(centre, 0.16f, comp.Colour.WithAlpha(0.2f));
        }
    }

    private bool Shared(Vector2 centre)
    {
        foreach (var rim in _rims)
        {
            if ((rim - centre).LengthSquared() < 0.15f * 0.15f)
                return true;
        }

        return false;
    }

    /// <summary>One tile of a pane seen on edge: two courses of hexes between two lines, along <paramref name="along"/>.</summary>
    private void Pane(DrawingHandleWorld handle, Vector2 centre, Vector2 along, Color colour, float strength)
    {
        const float half = 0.5f;
        const float thick = 0.17f;
        const float size = 0.125f;
        var up = new Vector2(-along.Y, along.X);
        _quad[0] = centre - along * half - up * thick;
        _quad[1] = centre + along * half - up * thick;
        _quad[2] = centre + along * half + up * thick;
        _quad[3] = centre - along * half + up * thick;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, colour.WithAlpha(0.13f * strength));
        handle.DrawLine(_quad[0], _quad[1], colour.WithAlpha(0.7f * strength));
        handle.DrawLine(_quad[3], _quad[2], colour.WithAlpha(0.7f * strength));

        // Eight to a tile, so the courses meet across the tiles of a wider ward.
        for (var i = 0; i < 4; i++)
        {
            var at = centre + along * (i * 0.25f - 0.375f);
            Hex(handle, at + up * 0.085f, size, colour.WithAlpha(0.4f * strength));
            Hex(handle, at + along * 0.125f - up * 0.085f, size, colour.WithAlpha(0.25f * strength));
        }
    }

    /// <summary>A ring of small hexes, leaving out every <paramref name="gap"/>th one if set.</summary>
    private void Ring(DrawingHandleWorld handle, Vector2 centre, float radius, float size, Color colour, int gap, float turn)
    {
        if (radius <= 0.05f)
            return;

        var count = Math.Max(6, (int) (MathF.Tau * radius / (size * 1.8f)));
        for (var i = 0; i < count; i++)
        {
            if (gap > 0 && i % gap == 0)
                continue;

            var angle = turn + i * MathF.Tau / count;
            Hex(handle, centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius, size, colour);
        }
    }

    private void Hex(DrawingHandleWorld handle, Vector2 centre, float radius, Color colour)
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
}
