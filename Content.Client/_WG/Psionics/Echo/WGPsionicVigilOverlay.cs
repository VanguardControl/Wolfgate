using System.Numerics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Echo;

/// <summary>
/// Vigil on the psion's own view: a small light for the one they are keeping an eye on. Over them if they are on screen, and
/// otherwise at the edge of it, on the side they are. Its colour and its beat are how they are doing.
/// </summary>
public sealed partial class WGPsionicVigilOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;

    /// <summary>How far in from the edge of the view it hangs, in pixels at a scale of one.</summary>
    private const float Inset = 46f;

    /// <summary>How quickly it follows what the server last said, as a share of the way each second.</summary>
    private const float Follow = 6f;

    private static readonly Color Dead = Color.FromHex("#8a94a8");

    private readonly Vector2[] _tail = new Vector2[3];
    private Vector2 _at;
    private bool _had;
    private TimeSpan _last;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGPsionicVigilOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye == _eye.CurrentEye && _player.LocalEntity is { } local
            && _entMan.HasComponent<WGPsionicVigilComponent>(local);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || !_entMan.TryGetComponent(_player.LocalEntity, out WGPsionicVigilComponent? vigil))
        {
            _had = false;
            return;
        }

        // Smoothed between the server's word, which comes twice a second.
        var now = _timing.RealTime;
        var step = Math.Clamp((float) (now - _last).TotalSeconds * Follow, 0f, 1f);
        _last = now;
        _at = _had && (vigil.At - _at).LengthSquared() < 400f ? Vector2.Lerp(_at, vigil.At, step) : vigil.At;
        _had = true;

        var here = vigil.Map == eye.Position.MapId;
        var scale = args.Viewport.RenderScale.X;
        var size = (Vector2) args.Viewport.Size;
        var bounds = args.ViewportBounds;
        var toBounds = new Vector2(bounds.Width / size.X, bounds.Height / size.Y);

        // Both boxes share a centre. The light keeps to the part of the view that is on screen.
        var half = (Vector2) WGPsionicScreen.Seen(args).Size / toBounds / 2f - new Vector2(Inset * scale);
        var screen = here ? args.Viewport.WorldToLocal(_at) : size / 2f - new Vector2(0f, half.Y);
        var offset = screen - size / 2f;
        var outside = here && (MathF.Abs(offset.X) > half.X || MathF.Abs(offset.Y) > half.Y);
        var way = offset.LengthSquared() > 1f ? Vector2.Normalize(offset) : -Vector2.UnitY;
        if (outside)
        {
            var reach = MathF.Min(half.X / MathF.Max(MathF.Abs(way.X), 0.001f), half.Y / MathF.Max(MathF.Abs(way.Y), 0.001f));
            offset = way * reach;
        }
        else if (here)
        {
            // Above their head rather than on their face.
            offset -= new Vector2(0f, 34f * scale);
        }

        var centre = bounds.TopLeft + (size / 2f + offset) * toBounds;
        Light(args.ScreenHandle, centre, toBounds.X * scale, vigil.State, outside ? way : null, here);
    }

    private void Light(DrawingHandleScreen handle, Vector2 at, float scale, WGPsionicVigilState state, Vector2? way, bool here)
    {
        var colour = ColourOf(state);
        var time = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : (float) _timing.RealTime.TotalSeconds;
        var beat = state switch
        {
            WGPsionicVigilState.Dead => 0.55f,
            WGPsionicVigilState.Dying => 0.55f + 0.45f * MathF.Abs(MathF.Sin(time * 5f)),
            WGPsionicVigilState.Hurt => 0.75f + 0.25f * MathF.Sin(time * 3f),
            _ => 0.8f + 0.12f * MathF.Sin(time * 1.4f),
        };

        // On another map there is only how they are. It hangs at the top, dimmer.
        if (!here)
            beat *= 0.6f;

        for (var i = 6; i >= 1; i--)
        {
            handle.DrawCircle(at, scale * (4f + i * 2.6f), colour.WithAlpha(0.045f * beat));
        }

        handle.DrawCircle(at, scale * 5.2f, Color.Black.WithAlpha(0.45f * beat));
        handle.DrawCircle(at, scale * 4.2f, colour.WithAlpha(0.95f * beat));
        handle.DrawCircle(at - new Vector2(1f, 1.2f) * scale, scale * 1.3f, Color.White.WithAlpha(0.8f * beat));
        handle.DrawCircle(at, scale * 9f, colour.WithAlpha(0.6f * beat), false);

        if (way is not { } towards)
            return;

        var side = new Vector2(-towards.Y, towards.X);
        var tip = at + towards * scale * 17f;
        _tail[0] = tip;
        _tail[1] = at + towards * scale * 11f + side * scale * 5f;
        _tail[2] = at + towards * scale * 11f - side * scale * 5f;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tail, colour.WithAlpha(0.85f * beat));
    }

    private static Color ColourOf(WGPsionicVigilState state) => state switch
    {
        WGPsionicVigilState.Well => WGPsionicEchoSystem.Light(WGPsionicMindState.Calm),
        WGPsionicVigilState.Hurt => WGPsionicEchoSystem.Light(WGPsionicMindState.Hurt),
        WGPsionicVigilState.Dying => WGPsionicEchoSystem.Light(WGPsionicMindState.Dying),
        _ => Dead,
    };
}
