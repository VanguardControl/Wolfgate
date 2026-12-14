using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Proteans;

/// <summary>
/// Draws a Protean's body layers with one of the shared goo shaders: plain, dripping, full of gaps or glittering. The
/// instances are shared by every Protean, and clothes keep their own look.
/// </summary>
public sealed partial class WGProteanVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Goo = "WGProteanGoo";
    private static readonly ProtoId<ShaderPrototype> Drips = "WGProteanGooDrips";
    private static readonly ProtoId<ShaderPrototype> Gaps = "WGProteanGooGaps";
    private static readonly ProtoId<ShaderPrototype> Glitter = "WGProteanGooGlitter";

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        Subs.CVar(_cfg, WGProteanCVars.GooShader, value => _enabled = value, true);
    }

    /// <summary>The body's layers were rebuilt, so the next frame puts the shader back.</summary>
    private void OnMarkingsApplied(Entity<WGProteanComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        if (TryComp(ent, out WGProteanVisualsComponent? visuals))
            visuals.Applied = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<WGProteanComponent, HumanoidAppearanceComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var protean, out var humanoid, out var sprite))
        {
            var wanted = Wanted(uid, protean);
            var visuals = EnsureComp<WGProteanVisualsComponent>(uid);
            if (visuals.Applied == wanted)
                continue;

            visuals.Applied = wanted;
            var shader = wanted == null ? null : _proto.Index<ShaderPrototype>(wanted).Instance();
            foreach (var key in humanoid.BaseLayers.Keys)
            {
                if (key != HumanoidVisualLayers.Eyes && sprite.LayerMapTryGet(key, out var index))
                    sprite.LayerSetShader(index, shader, wanted);
            }
        }
    }

    private string? Wanted(EntityUid uid, WGProteanComponent protean)
    {
        if (!_enabled)
            return null;

        if (_timing.CurTime < protean.ShimmerUntil)
            return Glitter;

        var damage = CompOrNull<DamageableComponent>(uid)?.TotalDamage.Float() ?? 0f;
        if (damage >= protean.HurtHeavy)
            return Gaps;

        return damage >= protean.HurtMedium ? Drips : Goo;
    }
}

/// <summary>The goo shader currently on a Protean's body layers.</summary>
[RegisterComponent]
public sealed partial class WGProteanVisualsComponent : Component
{
    [ViewVariables]
    public string? Applied;
}
