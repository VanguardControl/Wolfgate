using System.Numerics;
using Content.Shared._WG.Psionics.Kinesis;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>The edges of a crushed person's own screen darken, closing in as the weight grows.</summary>
public sealed partial class WGPsionicCrushOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Mask = "GradientCircleMask";

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly ShaderInstance _shader;

    public WGPsionicCrushOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Mask).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _player.LocalEntity is { } local && _entMan.HasComponent<WGPsionicCrushedComponent>(local);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } local
            || !_entMan.TryGetComponent<WGPsionicCrushedComponent>(local, out var crushed))
            return;

        var length = (crushed.Until - crushed.Started).TotalSeconds;
        var weight = length <= 0 ? 1f : (float) Math.Clamp((_timing.CurTime - crushed.Started).TotalSeconds / length, 0, 1);
        var radius = args.ViewportBounds.Width * (0.9f - 0.55f * weight);
        _shader.SetParameter("color", new Vector3(0f, 0f, 0f));
        _shader.SetParameter("darknessAlphaOuter", 0.75f + 0.25f * weight);
        _shader.SetParameter("darknessAlphaInner", 0f);
        _shader.SetParameter("innerCircleRadius", radius * 0.35f);
        _shader.SetParameter("innerCircleMaxRadius", radius * 0.35f);
        _shader.SetParameter("outerCircleRadius", radius);
        _shader.SetParameter("outerCircleMaxRadius", radius);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldAABB, Color.White);
        handle.UseShader(null);
    }
}
