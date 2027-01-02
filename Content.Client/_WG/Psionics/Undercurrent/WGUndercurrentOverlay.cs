using System.Numerics;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Undercurrent;

/// <summary>
/// The Undercurrent on the reached person's own screen: a tint and a feeling at the very edge of their sight, and a
/// thread's glow on the side that faces the psion. It never reaches past the outer edge.
/// </summary>
public sealed partial class WGUndercurrentOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGUndercurrentEdge";

    /// <summary>A feeling's alpha at the very edge of the view.</summary>
    private const float FeelingStrength = 0.4f;
    private const float FadeSeconds = 2.5f;

    /// <summary>A thread is at its faintest when the psion is this many tiles away or more.</summary>
    private const float ThreadFar = 40f;

    private readonly ShaderInstance _shader;
    private WGUndercurrentComponent? _under;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGUndercurrentOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _under = null;
        if (args.Viewport.Eye != _eye.CurrentEye
            || _player.LocalEntity is not { } local
            || !_entMan.TryGetComponent(local, out WGUndercurrentComponent? under))
        {
            return false;
        }

        var now = _timing.CurTime;
        if (now >= under.TintUntil && now >= under.FeelingUntil && now >= under.ThreadUntil)
            return false;

        _under = under;
        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_under is not { } under)
            return;

        var now = _timing.CurTime;
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        var real = (float) _timing.RealTime.TotalSeconds;

        var tint = under.TintStrength * Fade(under.TintUntil - now) * Pattern(under.TintPattern, real, still);
        var feeling = FeelingStrength * Fade(under.FeelingUntil - now);
        var thread = 0f;
        var facing = Vector2.Zero;
        if (now < under.ThreadUntil && (int) args.MapId == under.ThreadMap && args.Viewport.Eye is { } eye)
        {
            var away = (under.ThreadAt - eye.Position.Position).Length();
            thread = Fade(under.ThreadUntil - now) * MathHelper.Lerp(0.75f, 0.25f, Math.Clamp(away / ThreadFar, 0f, 1f));
            var offset = args.Viewport.WorldToLocal(under.ThreadAt) - (Vector2) args.Viewport.Size / 2f;
            if (offset.LengthSquared() > 16f)
                facing = Vector2.Normalize(offset);
        }

        _shader.SetParameter("tint", under.TintColour);
        _shader.SetParameter("tintStrength", tint);
        _shader.SetParameter("feel", under.FeelingColour);
        _shader.SetParameter("feelStrength", feeling);
        _shader.SetParameter("thread", under.ThreadColour);
        _shader.SetParameter("threadStrength", thread);
        _shader.SetParameter("threadDir", facing);
        var handle = args.ScreenHandle;
        handle.UseShader(_shader);
        handle.DrawRect(WGPsionicScreen.Seen(args), Color.White);
        handle.UseShader(null);
    }

    /// <summary>1 while there is time left, falling to 0 over the last moments.</summary>
    private static float Fade(TimeSpan left)
    {
        return Math.Clamp((float) left.TotalSeconds / FadeSeconds, 0f, 1f);
    }

    private static float Pattern(WGUndercurrentPattern pattern, float time, bool still)
    {
        if (still)
            return 1f;

        switch (pattern)
        {
            case WGUndercurrentPattern.Breath:
                return 0.6f + 0.4f * MathF.Sin(time * MathF.Tau / 5f);
            case WGUndercurrentPattern.Heartbeat:
                var beat = time % 1.1f;
                var first = MathF.Exp(-beat * beat / 0.004f);
                var second = MathF.Exp(-(beat - 0.28f) * (beat - 0.28f) / 0.006f);
                return 0.45f + 0.55f * Math.Clamp(first + second * 0.7f, 0f, 1f);
            default:
                return 1f;
        }
    }
}
