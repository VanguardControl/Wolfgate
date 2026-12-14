using Content.Client.Clothing;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Proteans;

/// <summary>
/// Draws a plate growing out of a Protean as it deploys, onto the Protean or its host. On a host the grown plate keeps
/// the Protean's colour in its seams. A bonded Protean's seams flicker while it goes hungry, until it runs thin and the
/// plates drop; with reduced motion they dim instead.
/// </summary>
public sealed partial class WGProteanPlateGrowthSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> GrowShader = "WGProteanPlateGrow";
    private static readonly ProtoId<ShaderPrototype> SeamShader = "WGProteanSeam";
    private static readonly TimeSpan GrowTime = TimeSpan.FromSeconds(0.7);

    /// <summary>How bright a hungry bonded Protean's seams are, at the middle of the flicker and with reduced motion.</summary>
    private const float HungryGlow = 0.5f;

    private bool _still;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModPartComponent, EquipmentVisualsUpdatedEvent>(OnVisualsUpdated);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, ComponentShutdown>(OnShutdown);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
    }

    private void OnVisualsUpdated(Entity<ModPartComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (Owner(ent) is not { } protean
            || protean != args.Equipee && !HasComp<WGProteanHostComponent>(args.Equipee) && !HasComp<WGProteanBondedHarnessComponent>(ent.Comp.Suit)
            || !TryComp(args.Equipee, out SpriteComponent? sprite))
            return;

        // Its layers are rebuilt on every change; only putting the plate on starts it growing.
        if (!TryComp(ent, out WGProteanPlateGrowthComponent? growth))
        {
            growth = AddComp<WGProteanPlateGrowthComponent>(ent);
            growth.Start = _timing.RealTime;
            growth.Wearer = args.Equipee;
            growth.Protean = protean;
            growth.Shader = _proto.Index(GrowShader).InstanceUnique();
            growth.Shader.SetParameter("progress", 0f);
            if (args.Equipee != protean && TryComp(protean, out WGProteanComponent? look))
            {
                growth.Seam = _proto.Index(SeamShader).InstanceUnique();
                growth.Seam.SetParameter("accent", new System.Numerics.Vector3(look.Accent.R, look.Accent.G, look.Accent.B));
            }
        }

        growth.Layers.Clear();
        if ((growth.Shader ?? growth.Seam) is not { } shader)
            return;

        foreach (var key in args.RevealedLayers)
        {
            // Layers with a shader of their own, such as lights, keep it.
            if (!sprite.LayerMapTryGet(key, out var index)
                || !sprite.TryGetLayer(index, out var layer)
                || layer.Shader != null)
                continue;

            sprite.LayerSetShader(index, shader);
            growth.Layers.Add(key);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<WGProteanPlateGrowthComponent>();
        while (query.MoveNext(out _, out var growth))
        {
            if (growth.Shader == null)
            {
                Flicker(growth);
                continue;
            }

            var progress = (float) ((_timing.RealTime - growth.Start) / GrowTime);
            if (progress < 1f)
                growth.Shader.SetParameter("progress", progress);
            else
                Finish(growth);
        }
    }

    private void Flicker(WGProteanPlateGrowthComponent growth)
    {
        if (growth.Seam == null || !TryComp(growth.Protean, out WGProteanBondedComponent? bonded))
            return;

        var glow = SeamGlow(bonded.Hungry, _still, _timing.RealTime.TotalSeconds);
        if (MathHelper.CloseTo(glow, growth.Glow))
            return;

        growth.Glow = glow;
        growth.Seam.SetParameter("glow", glow);
    }

    /// <summary>
    /// How bright a bonded Protean's seams are: whole while it is fed; hungry, an uneven flicker of about two a second,
    /// slow enough not to strobe, or a steady dimness when motion is reduced.
    /// </summary>
    public static float SeamGlow(bool hungry, bool still, double time)
    {
        if (!hungry)
            return 1f;

        if (still)
            return HungryGlow;

        return (float) (HungryGlow + 0.45 * Math.Sin(time * 5.1) * Math.Sin(time * 8.7 + 1.3));
    }

    private void OnUnequipped(Entity<WGProteanPlateGrowthComponent> ent, ref GotUnequippedEvent args)
    {
        RemCompDeferred<WGProteanPlateGrowthComponent>(ent);
    }

    private void OnShutdown(Entity<WGProteanPlateGrowthComponent> ent, ref ComponentShutdown args)
    {
        Finish(ent.Comp, removed: true);
        Finish(ent.Comp, removed: true);
    }

    /// <summary>The Protean whose plate this is.</summary>
    private EntityUid? Owner(Entity<ModPartComponent> part)
    {
        return part.Comp.Suit is { } suit && TryComp(suit, out WGProteanHarnessComponent? harness) ? harness.Protean : null;
    }

    /// <summary>Ends the growing; a host's plate keeps its seam tint until it comes off.</summary>
    private void Finish(WGProteanPlateGrowthComponent growth, bool removed = false)
    {
        if (growth.Shader is not { } shader)
        {
            if (removed && growth.Seam is { } seam)
            {
                Clear(growth, seam);
                growth.Seam = null;
                seam.Dispose();
            }

            return;
        }

        if (!removed && growth.Seam is { } kept)
        {
            Swap(growth, shader, kept);
            growth.Shader = null;
            shader.Dispose();
            return;
        }

        Clear(growth, shader);
        growth.Seam?.Dispose();
        growth.Seam = null;
        growth.Shader = null;
        shader.Dispose();
    }

    private void Swap(WGProteanPlateGrowthComponent growth, ShaderInstance from, ShaderInstance to)
    {
        if (!TryComp(growth.Wearer, out SpriteComponent? sprite))
            return;

        foreach (var key in growth.Layers)
        {
            if (sprite.LayerMapTryGet(key, out var index) && sprite.TryGetLayer(index, out var layer) && layer.Shader == from)
                sprite.LayerSetShader(index, to);
        }
    }

    private void Clear(WGProteanPlateGrowthComponent growth, ShaderInstance shader)
    {

        if (TryComp(growth.Wearer, out SpriteComponent? sprite))
        {
            foreach (var key in growth.Layers)
            {
                if (sprite.LayerMapTryGet(key, out var index)
                    && sprite.TryGetLayer(index, out var layer)
                    && layer.Shader == shader)
                    sprite.LayerSetShader(index, (ShaderInstance?) null);
            }
        }

        growth.Layers.Clear();
    }
}

/// <summary>On a plate a Protean is wearing, from the moment it deploys.</summary>
[RegisterComponent]
public sealed partial class WGProteanPlateGrowthComponent : Component
{
    public TimeSpan Start;
    public EntityUid Wearer;

    /// <summary>The Protean the plate is made of.</summary>
    public EntityUid Protean;

    /// <summary>Null once it has grown.</summary>
    public ShaderInstance? Shader;

    /// <summary>The seam tint on a host's plate, once it has grown.</summary>
    public ShaderInstance? Seam;

    /// <summary>How bright the seam tint was last drawn, where 1 is whole.</summary>
    public float Glow = 1f;

    public HashSet<string> Layers = new();
}
