using System.Linq;
using Content.Client.Clothing;
using Content.Client.DisplacementMap;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Proteans;

/// <summary>
/// A Protean's plates, on itself or its host: each grows out of it as it deploys, then shows the Protean's accent in its seams
/// and the Protean's own ears, horns and tail over it (WGProteanPlateGrowthSystem.Marks.cs). A bonded Protean's seams flicker
/// while it goes hungry, until it runs thin and the plates drop; with reduced motion they dim instead.
/// </summary>
public sealed partial class WGProteanPlateGrowthSystem : EntitySystem
{
    [Dependency] private ClientClothingSystem _clothing = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ProtoId<ShaderPrototype> GrowShader = "WGProteanPlateGrow";
    private static readonly ProtoId<ShaderPrototype> Displaced = "DisplacedDraw";
    private static readonly ResPath Seams = new("/Textures/_WG/Proteans/Seams");
    private static readonly TimeSpan GrowTime = TimeSpan.FromSeconds(0.7);

    private const string Textures = "/Textures/";
    private const string DisplacementSuffix = "-displacement";

    /// <summary>How bright a hungry bonded Protean's seams are, at the middle of the flicker and with reduced motion.</summary>
    private const float HungryGlow = 0.5f;

    /// <summary>The seam mask of each plate sheet looked up so far; null for one without.</summary>
    private readonly Dictionary<ResPath, RSI?> _masks = new();

    /// <summary>Wearers whose clothing is to be drawn anew.</summary>
    private readonly HashSet<EntityUid> _redraw = new();

    private bool _still;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModPartComponent, EquipmentVisualsUpdatedEvent>(OnVisualsUpdated);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGProteanPlateGrowthComponent, ComponentShutdown>(OnShutdown);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
    }

    /// <summary>Has a doll wear plates as if this Protean had grown them, for the creator.</summary>
    public void Preview(EntityUid plate, EntityUid wearer, EntityUid protean)
    {
        var growth = EnsureComp<WGProteanPlateGrowthComponent>(plate);
        growth.Wearer = wearer;
        growth.Protean = protean;
        growth.Preview = true;
        growth.Stale = true;
    }

    private void OnVisualsUpdated(Entity<ModPartComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (!TryComp(args.Equipee, out SpriteComponent? spriteComp))
            return;

        // Its layers are rebuilt on every change; only putting the plate on starts it growing.
        if (!TryComp(ent, out WGProteanPlateGrowthComponent? growth))
        {
            if (Owner(ent) is not { } protean
                || protean != args.Equipee && !HasComp<WGProteanHostComponent>(args.Equipee) && !HasComp<WGProteanBondedHarnessComponent>(ent.Comp.Suit))
                return;

            growth = AddComp<WGProteanPlateGrowthComponent>(ent);
            growth.Start = _timing.RealTime;
            growth.Wearer = args.Equipee;
            growth.Protean = protean;
            growth.Shader = _proto.Index(GrowShader).InstanceUnique();
            growth.Shader.SetParameter("progress", 0f);
        }

        var sprite = new Entity<SpriteComponent?>(args.Equipee, spriteComp);
        growth.Layers.Clear();
        if (growth.Shader is { } shader)
        {
            foreach (var key in args.RevealedLayers)
            {
                // Layers with a shader of their own, such as lights, keep it.
                if (!_sprite.LayerMapTryGet(sprite, key, out var index, false)
                    || !_sprite.TryGetLayer(sprite, index, out var layer, false)
                    || layer.Shader != null
                    || layer.ShaderPrototype != null)
                    continue;

                spriteComp.LayerSetShader(index, shader);
                growth.Layers.Add(key);
            }
        }

        growth.Stale = false;
        AddSeams(sprite, growth, args.RevealedLayers);
        AddMarks(sprite, growth, args.Slot, args.RevealedLayers);
        PaintSeams(sprite, growth);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<WGProteanPlateGrowthComponent>();
        while (query.MoveNext(out _, out var growth))
        {
            if (!TryComp(growth.Wearer, out SpriteComponent? sprite))
                continue;

            if (growth.Shader is { } shader)
            {
                var progress = (float) ((_timing.RealTime - growth.Start) / GrowTime);
                if (progress < 1f)
                    shader.SetParameter("progress", progress);
                else
                    Finish(growth);
            }

            PaintSeams((growth.Wearer, sprite), growth);
            UpdateMarks((growth.Wearer, sprite), growth);
            if (growth.Stale)
                _redraw.Add(growth.Wearer);
        }

        foreach (var wearer in _redraw)
        {
            if (TryComp(wearer, out InventoryComponent? inventory))
                _clothing.InitClothing(wearer, inventory);
        }

        _redraw.Clear();
    }

    /// <summary>
    /// Lays a plate's seam mask over each of its layers. The keys join the plate's own, so clothing takes them off with it and a
    /// custom body refits them with it.
    /// </summary>
    private void AddSeams(Entity<SpriteComponent?> sprite, WGProteanPlateGrowthComponent growth, HashSet<string> revealed)
    {
        growth.Seams.Clear();
        foreach (var key in revealed.ToArray())
        {
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false)
                || !_sprite.TryGetLayer(sprite, index, out var plate, false)
                || plate.CopyToShaderParameters != null
                || plate.ActualRsi is not { } art
                || plate.State.Name is not { } state
                || MaskOf(art.Path) is not { } mask
                || !mask.TryGetState(state, out _))
                continue;

            var seam = $"{key}-wg-protean-seam";
            if (!revealed.Add(seam))
                continue;

            var added = _sprite.AddRsiLayer(sprite, state, mask, index + 1);
            _sprite.LayerMapSet(sprite, seam, added);
            _sprite.LayerSetOffset(sprite, added, plate.Offset);
            _sprite.LayerSetScale(sprite, added, plate.Scale);
            _sprite.LayerSetVisible(sprite, added, plate.Visible);
            // Until the Protean's accent is known.
            _sprite.LayerSetColor(sprite, added, Color.Transparent);
            growth.Seams.Add(seam);
            Displace(sprite, key, seam, plate, revealed);
        }
    }

    /// <summary>Reshapes a seam layer with the map its plate is reshaped with, if any.</summary>
    private void Displace(Entity<SpriteComponent?> sprite, string key, string seam, SpriteComponent.Layer plate, HashSet<string> revealed)
    {
        if (!_sprite.TryGetLayer(sprite, key + DisplacementSuffix, out var map, false)
            || map.ActualRsi is not { } art
            || map.State.Name is not { } state
            || !_sprite.LayerMapTryGet(sprite, seam, out var index, false))
            return;

        var data = new DisplacementData
        {
            ShaderOverride = plate.ShaderPrototype?.Id ?? Displaced.Id,
            SizeMaps = new Dictionary<int, PrototypeLayerData>
            {
                [EyeManager.PixelsPerMeter] = new() { RsiPath = art.Path.ToString(), State = state },
            },
        };
        _displacement.TryAddDisplacement(data, sprite.Comp!, index, seam, revealed);
    }

    private RSI? MaskOf(ResPath plate)
    {
        if (!_masks.TryGetValue(plate, out var mask))
            _masks[plate] = mask = _resources.TryGetResource<RSIResource>(MaskPath(plate), out var found) ? found.RSI : null;

        return mask;
    }

    /// <summary>Where the seam mask of a plate's sprite sheet is, named after the sheet's own path (Tools/_WG/Proteans/seams.py).</summary>
    public static ResPath MaskPath(ResPath plate)
    {
        var path = plate.CanonPath;
        if (path.StartsWith(Textures))
            path = path.Substring(Textures.Length);

        if (path.EndsWith(".rsi"))
            path = path.Substring(0, path.Length - ".rsi".Length);

        return Seams / $"{path.Replace('/', '_').ToLowerInvariant().Trim('_')}.rsi";
    }

    /// <summary>Colours the seams: they come in as the plate grows, and flicker while a bonded Protean is hungry.</summary>
    private void PaintSeams(Entity<SpriteComponent?> sprite, WGProteanPlateGrowthComponent growth)
    {
        if (growth.Seams.Count == 0 || !TryComp(growth.Protean, out WGProteanComponent? look))
            return;

        var glow = growth.Shader == null ? 1f : Math.Clamp((float) ((_timing.RealTime - growth.Start) / GrowTime), 0f, 1f);
        if (TryComp(growth.Protean, out WGProteanBondedComponent? bonded))
            glow *= SeamGlow(bonded.Hungry, _still, _timing.RealTime.TotalSeconds);

        var colour = look.Accent.WithAlpha(glow);
        foreach (var seam in growth.Seams)
        {
            if (_sprite.LayerMapTryGet(sprite, seam, out var index, false))
                _sprite.LayerSetColor(sprite, index, colour);
        }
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
        Finish(ent.Comp);
        ForgetMarks(ent.Comp);
    }

    /// <summary>The Protean whose plate this is.</summary>
    private EntityUid? Owner(Entity<ModPartComponent> part)
    {
        return part.Comp.Suit is { } suit && TryComp(suit, out WGProteanHarnessComponent? harness) ? harness.Protean : null;
    }

    /// <summary>Ends the growing.</summary>
    private void Finish(WGProteanPlateGrowthComponent growth)
    {
        if (growth.Shader is not { } shader)
            return;

        if (TryComp(growth.Wearer, out SpriteComponent? sprite))
        {
            foreach (var key in growth.Layers)
            {
                if (_sprite.LayerMapTryGet((growth.Wearer, sprite), key, out var index, false)
                    && _sprite.TryGetLayer((growth.Wearer, sprite), index, out var layer, false)
                    && layer.Shader == shader)
                    sprite.LayerSetShader(index, (ShaderInstance?) null);
            }
        }

        growth.Layers.Clear();
        growth.Shader = null;
        shader.Dispose();
    }
}

/// <summary>On a plate a Protean is wearing, or its host is, from the moment it deploys.</summary>
[RegisterComponent]
public sealed partial class WGProteanPlateGrowthComponent : Component
{
    public TimeSpan Start;
    public EntityUid Wearer;

    /// <summary>The Protean the plate is made of.</summary>
    public EntityUid Protean;

    /// <summary>Null once it has grown.</summary>
    public ShaderInstance? Shader;

    /// <summary>The plate's layers that are growing.</summary>
    public readonly HashSet<string> Layers = new();

    /// <summary>The seam layers over the plate.</summary>
    public readonly List<string> Seams = new();

    /// <summary>The Protean's markings drawn over the plate, each with the layer of its own body it repeats, if it wears the plate itself.</summary>
    public readonly List<(string Key, string? Own)> Marks = new();

    /// <summary>Which drawing of the Protean's markings <see cref="Marks"/> is from (<see cref="WGProteanVisualsComponent.Version"/>).</summary>
    public int MarksVersion;

    /// <summary>The plate is to be drawn anew.</summary>
    public bool Stale;

    /// <summary>Worn by a doll in the creator, whose suit has no harness.</summary>
    public bool Preview;
}
