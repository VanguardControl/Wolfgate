using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Undertow;

/// <summary>
/// The field view keeps the room visible beneath a standing wave. Other psions appear in their
/// own colour, and noise as ripples in the water where it happened.
/// </summary>
public sealed partial class WGPsionicLookOverlay : Overlay
{

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float FadeIn = 0.4f;
    private const float RingSeconds = 5f;
    private const float EchoSeconds = 120f;

    private readonly WGPsionicLookSystem _system;
    private readonly SharedTransformSystem _transform;
    private TimeSpan _start;

    /// <summary>True with reduced motion: nothing ripples outward, it only fades.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicLookOverlay(WGPsionicLookSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _transform = _entMan.System<SharedTransformSystem>();
    }

    public void Begin()
    {
        _start = _timing.RealTime;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!_entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) || args.Viewport.Eye != eye.Eye)
            return false;

        var now = _timing.RealTime;
        _system.Ripples.RemoveAll(r => r.Ripple.Age + (float) (now - r.Heard).TotalSeconds > EchoSeconds);
        return !_system.Covered;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.RealTime;
        var strength = Math.Clamp((float) (now - _start).TotalSeconds / FadeIn, 0f, 1f);

        DrawWave(handle, strength);
        var time = (float) now.TotalSeconds;
        foreach (var (ripple, heard) in _system.Ripples)
        {
            if (_entMan.GetEntity(ripple.Map) is not { Valid: true } map
                || !_entMan.TryGetComponent(map, out TransformComponent? mapXform)
                || mapXform.MapID != args.MapId)
                continue;

            DrawRipple(handle, ripple, ripple.Age + (float) (now - heard).TotalSeconds, time, strength);
        }

        foreach (var glow in _system.Glows)
        {
            var at = glow.Position;
            if (_entMan.GetEntity(glow.Entity) is { Valid: true } uid
                && _entMan.TryGetComponent(uid, out TransformComponent? xform)
                && xform.MapID == args.MapId)
            {
                at = _transform.GetWorldPosition(xform);
            }
            else if (_entMan.GetEntity(glow.Map) is not { Valid: true } map
                     || !_entMan.TryGetComponent(map, out TransformComponent? mapXform)
                     || mapXform.MapID != args.MapId)
            {
                continue;
            }

            DrawGlow(handle, at, glow.Colour, glow.Sunk, time, strength);
        }

        _system.InvokeDrawExtra(handle, args.WorldBounds, args.MapId);
    }

    private void DrawWave(DrawingHandleWorld handle, float strength)
    {
        if (!_entMan.TryGetComponent(_player.LocalEntity,out TransformComponent? observer))
            return;
        var at = _transform.GetWorldPosition(observer);
        var colour = _system.Signature;
        var time = Still ? 0f : _system.Clock;
        handle.DrawCircle(at, .66f,colour.WithAlpha(.07f*strength));
        handle.DrawCircle(at, .65f,colour.WithAlpha(.6f*strength),false);
        for (var j=0;j<6;j++)
        {
            Vector2 prior=default;
            for (var i=0;i<=120;i++)
            {
                var q=MathF.Tau*i/120;
                var r=1.25f+.095f*j+.22f*MathF.Sin(3*q+time*.65f+j*.45f)+.18f*MathF.Cos(2*q-time-j*.34f);
                var p=at+new Vector2(MathF.Cos(q),.77f*MathF.Sin(q))*r;
                if (i>0)
                    handle.DrawLine(prior,p,colour.WithAlpha((j%3==0?.6f:.3f)*strength));
                prior=p;
            }
        }
        for(var i=0;i<84;i++)
        {
            var q=i*2.39996f+time*.16f;
            var d=.9f+.34f*MathF.Sin(i*61-time*.6f)+.48f*MathF.Cos(2*q-time*.35f)+1.27f*(i%17)/17;
            var p=at+d*new Vector2(MathF.Cos(q),MathF.Sin(q)*.77f);
            handle.DrawCircle(p,i%8==0?.028f:.016f,colour.WithAlpha((.5f+.4f*MathF.Cos(i+time))*strength));
        }
        if (_system.Age < 1.8f)
        {
            var q = _system.Age/1.8f;
            var r = Still ? 6 : 6*(1-(1-q)*(1-q));
            handle.DrawCircle(at,r,colour.WithAlpha(1-q),false);
            handle.DrawCircle(at,r+.08f,colour.WithAlpha((1-q)*.5f),false);
        }
    }

    private void DrawGlow(DrawingHandleWorld handle, Vector2 at, Color colour, bool sunk, float time, float strength)
    {
        var pulse = Still ? 1f : 0.85f + 0.15f * MathF.Sin(time * 2.2f + at.X);
        handle.DrawCircle(at, 1.1f * pulse, colour.WithAlpha(0.12f * strength));
        handle.DrawCircle(at, 0.7f * pulse, colour.WithAlpha(0.2f * strength));
        if (sunk)
        {
            handle.DrawCircle(at, 0.45f, Color.Black.WithAlpha(0.6f * strength));
            handle.DrawCircle(at, 0.5f, colour.WithAlpha(0.8f * strength), false);
            return;
        }

        handle.DrawCircle(at, 0.4f, colour.WithAlpha(0.4f * strength));
    }

    /// <summary>
    /// Noise as weather: rings spreading out from where it happened, then water that stays disturbed; where someone
    /// died, their shape stands pale for a while.
    /// </summary>
    private void DrawRipple(DrawingHandleWorld handle, WGUndertowRipple ripple, float age, float time, float strength)
    {
        var fade = Math.Clamp(1f - age / EchoSeconds, 0f, 1f) * strength;
        var at = ripple.Position;
        if (ripple.Kind == WGUndertowRippleKind.Death)
        {
            var pale = new Color(0.8f, 0.85f, 0.95f, 0.35f * fade);
            handle.DrawCircle(at + new Vector2(0f, 0.55f), 0.18f, pale);
            handle.DrawLine(at + new Vector2(0f, 0.37f), at + new Vector2(0f, -0.25f), pale);
            handle.DrawLine(at + new Vector2(0f, -0.25f), at + new Vector2(-0.2f, -0.6f), pale);
            handle.DrawLine(at + new Vector2(0f, -0.25f), at + new Vector2(0.2f, -0.6f), pale);
            handle.DrawLine(at + new Vector2(-0.3f, 0.15f), at + new Vector2(0.3f, 0.15f), pale);
            return;
        }

        var size = ripple.Kind == WGUndertowRippleKind.Blast ? 2.5f : 1f;
        size *= 0.6f + Math.Clamp(ripple.Strength, 0f, 3f) * 0.4f;
        var colour = ripple.Kind == WGUndertowRippleKind.Blast ? new Color(0.75f, 0.85f, 1f) : _system.Signature;

        if (age < RingSeconds)
        {
            var t = age / RingSeconds;
            var alpha = (1f - t) * (1f - t) * strength;
            for (var ring = 0; ring < 3; ring++)
            {
                var radius = Still ? size * (1f + ring) : size * (0.5f + ring * 0.8f + t * 4f);
                handle.DrawCircle(at, radius, colour.WithAlpha(0.6f * alpha / (1 + ring)), false);
            }
        }

        // Two faint, counter-pulsing wavefronts linger at the source.
        var wobble = Still ? 0f : 0.12f * MathF.Sin(time * 1.3f + at.Y);
        handle.DrawCircle(at, size * (1.2f + wobble), colour.WithAlpha(0.22f * fade), false);
        handle.DrawCircle(at, size * (0.7f - wobble), colour.WithAlpha(0.14f * fade), false);
    }
}
