using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Body.Part;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>
/// Draws a phantom limb: the one the body lost, in its psion's colour and see-through, over whatever it is wearing. A custom
/// body has no drawing of the limb to borrow, so there only the hand's work shows.
/// </summary>
public sealed partial class WGPsionicPhantomLimbVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const float Alpha = 0.5f;

    private enum PhantomLayer : byte
    {
        Upper,
        Lower,
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGPsionicPhantomLimbComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<WGPsionicPhantomLimbComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || !string.IsNullOrEmpty(humanoid.BodyRig))
            return;

        var (upper, lower) = Layers(ent.Comp);
        Show((ent, sprite), PhantomLayer.Upper, upper is { } layer ? humanoid.BaseLayers.GetValueOrDefault(layer)?.BaseSprite : null);
        Show((ent, sprite), PhantomLayer.Lower, humanoid.BaseLayers.GetValueOrDefault(lower)?.BaseSprite);
        Paint((ent, sprite), ent.Comp, Alpha);
    }

    private void OnShutdown(Entity<WGPsionicPhantomLimbComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || TerminatingOrDeleted(ent))
            return;

        _sprite.RemoveLayer((ent, sprite), PhantomLayer.Upper, false);
        _sprite.RemoveLayer((ent, sprite), PhantomLayer.Lower, false);
    }

    /// <summary>The two drawings a limb is made of: the arm or leg, unless only its hand is gone, and the hand or foot.</summary>
    private static (HumanoidVisualLayers? Upper, HumanoidVisualLayers Lower) Layers(WGPsionicPhantomLimbComponent phantom)
    {
        return phantom.Limb switch
        {
            BodyPartType.Leg => phantom.Right
                ? (HumanoidVisualLayers.RLeg, HumanoidVisualLayers.RFoot)
                : (HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot),
            BodyPartType.Hand => (null, phantom.Right ? HumanoidVisualLayers.RHand : HumanoidVisualLayers.LHand),
            _ => phantom.Right
                ? (HumanoidVisualLayers.RArm, HumanoidVisualLayers.RHand)
                : (HumanoidVisualLayers.LArm, HumanoidVisualLayers.LHand),
        };
    }

    private void Show(Entity<SpriteComponent?> ent, PhantomLayer key, SpriteSpecifier? drawing)
    {
        _sprite.RemoveLayer(ent, key, false);
        if (drawing == null)
            return;

        var layer = _sprite.AddLayer(ent, drawing);
        _sprite.LayerMapSet(ent, key, layer);
        ent.Comp?.LayerSetShader(layer, "unshaded");
    }

    private void Paint(Entity<SpriteComponent?> ent, WGPsionicPhantomLimbComponent phantom, float alpha)
    {
        var colour = phantom.Colour.WithAlpha(alpha);
        foreach (var key in new[] { PhantomLayer.Upper, PhantomLayer.Lower })
        {
            if (_sprite.LayerMapTryGet(ent, key, out var layer, false))
                _sprite.LayerSetColor(ent, layer, colour);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_cfg.GetCVar(CCVars.ReducedMotion))
            return;

        var time = (float) _timing.RealTime.TotalSeconds;
        var query = EntityQueryEnumerator<WGPsionicPhantomLimbComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var phantom, out var sprite))
        {
            Paint((uid, sprite), phantom, Alpha + 0.12f * MathF.Sin(time * 2.3f + uid.Id));
        }
    }
}
