using Content.Client.Clothing;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Clothing;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Proteans;

/// <summary>
/// Draws a plate growing out of a Protean as it deploys, onto the Protean or its host. On a host the grown plate keeps
/// the Protean's colour in its seams.
/// </summary>
public sealed partial class WGProteanPlateGrowthSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> GrowShader = "WGProteanPlateGrow";
    private static readonly ProtoId<ShaderPrototype> SeamShader = "WGProteanSeam";
    private static readonly TimeSpan GrowTime = TimeSpan.FromSeconds(0.7);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModPartComponent, EquipmentVisualsUpdatedEvent>(OnVisualsUpdated);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnVisualsUpdated(Entity<ModPartComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (Owner(ent) is not { } protean
            || protean != args.Equipee && !HasComp<WGProteanHostComponent>(args.Equipee) && !HasComp<WGProteanKeptHarnessComponent>(ent.Comp.Suit)
            || !TryComp(args.Equipee, out SpriteComponent? sprite))
            return;

        // Its layers are rebuilt on every change; only putting the plate on starts it growing.
        if (!TryComp(ent, out WGProteanPlateGrowthComponent? growth))
        {
            growth = AddComp<WGProteanPlateGrowthComponent>(ent);
            growth.Start = _timing.RealTime;
            growth.Wearer = args.Equipee;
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
                continue;

            var progress = (float) ((_timing.RealTime - growth.Start) / GrowTime);
            if (progress < 1f)
                growth.Shader.SetParameter("progress", progress);
            else
                Finish(growth);
        }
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

    /// <summary>Null once it has grown.</summary>
    public ShaderInstance? Shader;

    /// <summary>The seam tint on a host's plate, once it has grown.</summary>
    public ShaderInstance? Seam;

    public HashSet<string> Layers = new();
}
