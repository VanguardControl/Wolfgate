using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Tell;

/// <summary>
/// The tell, for the eyes: a ripple in the psion's colour runs in from the edge of the view as the sound drops out.
/// A global field effect uses the same ripple, slower and deeper.
/// </summary>
public sealed partial class WGPsionicTellOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicTell";

    private readonly ShaderInstance _shader;
    private TimeSpan _start;
    private float _seconds;
    private float _reach;
    private float _peak;
    private Color _colour;

    /// <summary>True with reduced motion: the ripple holds still.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGPsionicTellOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Shader).InstanceUnique();
    }

    /// <summary>Starts a ripple. A stronger one that is still showing is left alone.</summary>
    public void Start(float seconds, Color colour, WGPsionicTellKind kind)
    {
        var peak = kind switch
        {
            WGPsionicTellKind.Capstone => 1f,
            WGPsionicTellKind.Presence => 0.85f,
            _ => 0.6f,
        };
        if (Elapsed() < _seconds && peak < _peak)
            return;

        _start = _timing.RealTime;
        _seconds = Math.Max(0.35f, seconds) + 0.35f;
        _colour = colour;
        _peak = peak;
        _reach = kind switch
        {
            WGPsionicTellKind.Capstone => 0.3f,
            WGPsionicTellKind.Presence => 0.45f,
            _ => 0.16f,
        };
    }

    private float Elapsed() => (float) (_timing.RealTime - _start).TotalSeconds;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return Elapsed() < _seconds;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var t = Elapsed();
        var progress = Math.Clamp(t / _seconds, 0f, 1f);
        var envelope = Math.Clamp(t / 0.06f, 0f, 1f) * (1f - progress * progress);

        _shader.SetParameter("strength", envelope * _peak);
        _shader.SetParameter("progress", progress);
        _shader.SetParameter("reach", _reach);
        _shader.SetParameter("tint", _colour);
        _shader.SetParameter("still", Still);
        var handle = args.ScreenHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.ViewportBounds, Color.White);
        handle.UseShader(null);
    }
}
