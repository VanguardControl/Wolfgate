using System.Numerics;
using Content.Shared._WG.Psionics.Fold;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Fold;

/// <summary>Fold in the world: the Gate's rifts, and Seams for those who can see them.</summary>
public sealed partial class WGPsionicFoldOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly SharedTransformSystem _xforms;
    private readonly Vector2[] _corners = new Vector2[6];

    /// <summary>True with reduced motion: nothing turns or pulses.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicFoldOverlay()
    {
        IoCManager.InjectDependencies(this);
        _xforms = _entMan.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var real = (float) _timing.RealTime.TotalSeconds;
        var turn = Still ? 0f : real * 0.8f;
        var pulse = Still ? 1f : 0.8f + 0.2f * MathF.Sin(real * 3f);

        var rifts = _entMan.EntityQueryEnumerator<WGPsionicRiftComponent, TransformComponent>();
        while (rifts.MoveNext(out _, out var rift, out var xform))
        {
            if (xform.MapID != args.MapId || rift.Until <= now)
                continue;

            var open = Still ? 1f : Math.Clamp((float) (now - rift.Start).TotalSeconds / 0.4f, 0f, 1f);
            var closing = Math.Clamp((float) (rift.Until - now).TotalSeconds / 1f, 0f, 1f);
            var size = open * closing;
            var centre = _xforms.GetWorldPosition(xform);
            handle.DrawCircle(centre, 0.42f * size, Color.Black.WithAlpha(0.55f * size));
            handle.DrawCircle(centre, 0.3f * size, rift.Colour.WithAlpha(0.12f * size));
            Ring(handle, centre, 0.45f * size, 0.07f, rift.Colour.WithAlpha(0.8f * pulse * size), turn);
            Ring(handle, centre, 0.3f * size, 0.05f, rift.Colour.WithAlpha(0.45f * pulse * size), -turn * 1.5f);
        }

        var seams = _entMan.EntityQueryEnumerator<WGPsionicSeamComponent, TransformComponent>();
        while (seams.MoveNext(out _, out var seam, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var centre = _xforms.GetWorldPosition(xform);
            Hex(handle, centre, 0.32f, seam.Colour.WithAlpha(0.6f * pulse));
            Hex(handle, centre, 0.18f, seam.Colour.WithAlpha(0.35f * pulse));
            handle.DrawLine(centre - new Vector2(0.28f, 0f), centre + new Vector2(0.28f, 0f), seam.Colour.WithAlpha(0.7f * pulse));
        }
    }

    private void Ring(DrawingHandleWorld handle, Vector2 centre, float radius, float size, Color colour, float turn)
    {
        if (radius <= 0.02f)
            return;

        var count = Math.Max(6, (int) (MathF.Tau * radius / (size * 1.8f)));
        for (var i = 0; i < count; i++)
        {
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
