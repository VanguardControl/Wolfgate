using Content.Shared._WG.Psionics.Echo;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Echo;

/// <summary>Dread on its victim's own screen: the colour drains, hex seams creep in from the edges, a shape passes beneath.</summary>
public sealed partial class WGPsionicDreadOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicDread";
    private const float FadeSeconds = 2f;

    private readonly ShaderInstance _shader;
    private WGPsionicDreadComponent? _dread;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public WGPsionicDreadOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _dread = null;
        if (!_entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
            || args.Viewport.Eye != eye.Eye
            || !_entMan.TryGetComponent(_player.LocalEntity, out WGPsionicDreadComponent? dread))
            return false;

        _dread = dread;
        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || _dread is not { } dread)
            return;

        var now = _timing.CurTime;
        var total = Math.Max(1f, (float) (dread.Until - dread.Start).TotalSeconds);
        var elapsed = (float) (now - dread.Start).TotalSeconds;
        var left = (float) (dread.Until - now).TotalSeconds;
        var strength = Math.Clamp(Math.Min(elapsed, left) / FadeSeconds, 0f, 1f);
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        var size = args.Viewport.Size;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("strength", strength);
        _shader.SetParameter("creep", still ? 0.6f : Math.Clamp(elapsed / total * 1.5f, 0f, 1f));
        _shader.SetParameter("time", still ? 0f : (float) _timing.RealTime.TotalSeconds);
        _shader.SetParameter("aspect", size.Y > 0 ? size.X / (float) size.Y : 1f);
        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
