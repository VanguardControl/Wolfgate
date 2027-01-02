using System.Numerics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Echo;

/// <summary>
/// The one mind a psion is reading, on their own view and through any wall: a small light in the colour of how it is. It burns
/// red while that person means harm, and once they strike at somebody a thread runs to whoever it was.
/// </summary>
public sealed partial class WGPsionicReadOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly Color Harm = Color.FromHex("#ff1f3d");

    /// <summary>How quickly it follows what the server last said, as a share of the way each second.</summary>
    private const float Follow = 9f;

    /// <summary>How many pieces the thread is drawn in, and how far it strays, in tiles.</summary>
    private const int Pieces = 14;
    private const float Stray = 0.12f;

    private readonly WGPsionicEchoSystem _echo;
    private Vector2 _at;
    private Vector2 _meant;
    private bool _had;
    private TimeSpan _last;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicReadOverlay(WGPsionicEchoSystem echo)
    {
        IoCManager.InjectDependencies(this);
        _echo = echo;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        WGPsionicMindLight? found = null;
        foreach (var mind in _echo.Minds)
        {
            if (mind.Marked)
                found = mind;
        }

        if (found is not { } light || _entMan.GetEntity(light.Map) is not { Valid: true } map
            || !_entMan.TryGetComponent(map, out MapComponent? comp) || comp.MapId != args.MapId)
        {
            _had = false;
            return;
        }

        var now = _timing.RealTime;
        var step = Math.Clamp((float) (now - _last).TotalSeconds * Follow, 0f, 1f);
        _last = now;
        var near = _had && (light.Position - _at).LengthSquared() < 100f;
        _at = near ? Vector2.Lerp(_at, light.Position, step) : light.Position;
        _meant = near && (light.Meant - _meant).LengthSquared() < 100f ? Vector2.Lerp(_meant, light.Meant, step) : light.Meant;
        _had = true;

        var time = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : (float) now.TotalSeconds;
        var handle = args.WorldHandle;
        var colour = light.Harm ? Harm : WGPsionicEchoSystem.Light(light.State);
        var pulse = light.Harm
            ? 0.75f + 0.25f * MathF.Pow(MathF.Abs(MathF.Sin(time * 4.2f)), 3f)
            : 0.8f + 0.2f * MathF.Sin(time * 2f);

        if (light.Harm && light.Meant != light.Position)
            Thread(handle, _at, _meant, time);

        var size = light.Harm ? 1.25f : 1f;
        handle.DrawCircle(_at, 0.55f * size, colour.WithAlpha(0.10f * pulse));
        handle.DrawCircle(_at, 0.36f * size, colour.WithAlpha(0.16f * pulse));
        handle.DrawCircle(_at, 0.15f * size, colour.WithAlpha(0.9f * pulse));
        handle.DrawCircle(_at, 0.05f * size, Color.White.WithAlpha(0.8f * pulse));
        handle.DrawCircle(_at, (0.62f + 0.06f * MathF.Sin(time * 3f)) * size, colour.WithAlpha(0.6f), false);
        if (!light.Harm)
            return;

        // Six points stand off it, all of them outwards.
        for (var i = 0; i < 6; i++)
        {
            var way = new Angle(MathF.Tau * i / 6f + time * 0.4f).ToVec();
            var side = new Vector2(-way.Y, way.X) * 0.055f;
            var foot = _at + way * 0.8f;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList,
                new[] { foot - side, foot + side, foot + way * (0.2f + 0.12f * pulse) }, colour.WithAlpha(0.8f * pulse));
        }
    }

    /// <summary>A thread that wavers in the middle and is brightest where it ends.</summary>
    private static void Thread(DrawingHandleWorld handle, Vector2 from, Vector2 to, float time)
    {
        var way = to - from;
        var length = way.Length();
        if (length < 0.1f)
            return;

        var side = new Vector2(-way.Y, way.X) / length;
        var last = from;
        for (var i = 1; i <= Pieces; i++)
        {
            var along = i / (float) Pieces;
            var stray = MathF.Sin(along * MathF.PI) * MathF.Sin(along * 9f - time * 5f) * Stray;
            var next = from + way * along + side * stray;
            var colour = Harm.WithAlpha(0.35f + 0.55f * along);
            handle.DrawLine(last, next, colour);
            handle.DrawLine(last + side * 0.02f, next + side * 0.02f, colour.WithAlpha(colour.A * 0.6f));
            last = next;
        }

        handle.DrawCircle(to, 0.5f, Harm.WithAlpha(0.7f), false);
    }
}
