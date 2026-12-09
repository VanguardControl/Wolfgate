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

/// <summary>Draws a plate growing out of a Protean's body as it deploys.</summary>
public sealed partial class WGProteanPlateGrowthSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> GrowShader = "WGProteanPlateGrow";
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
        if (!HasComp<WGProteanComponent>(args.Equipee) || !TryComp(args.Equipee, out SpriteComponent? sprite))
            return;

        // Its layers are rebuilt on every change; only putting the plate on starts it growing.
        if (!TryComp(ent, out WGProteanPlateGrowthComponent? growth))
        {
            growth = AddComp<WGProteanPlateGrowthComponent>(ent);
            growth.Start = _timing.RealTime;
            growth.Wearer = args.Equipee;
            growth.Shader = _proto.Index(GrowShader).InstanceUnique();
            growth.Shader.SetParameter("progress", 0f);
        }

        growth.Layers.Clear();
        if (growth.Shader == null)
            return;

        foreach (var key in args.RevealedLayers)
        {
            // Layers with a shader of their own, such as lights, keep it.
            if (!sprite.LayerMapTryGet(key, out var index)
                || !sprite.TryGetLayer(index, out var layer)
                || layer.Shader != null)
                continue;

            sprite.LayerSetShader(index, growth.Shader);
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
        Finish(ent.Comp);
    }

    private void Finish(WGProteanPlateGrowthComponent growth)
    {
        if (growth.Shader is not { } shader)
            return;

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
        growth.Shader = null;
        shader.Dispose();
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

    public HashSet<string> Layers = new();
}
