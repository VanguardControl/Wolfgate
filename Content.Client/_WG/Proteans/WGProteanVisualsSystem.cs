using Content.Client._WG.BodyRig;
using Content.Client._WG.Genitals;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.Proteans;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Proteans;

/// <summary>
/// Draws a Protean's body, everything its player added to it and everything split off it with the shader of its look. The
/// instances are shared, one for each look and step of damage. Clothes, and anything a player made glow, keep their own look.
/// </summary>
public sealed partial class WGProteanVisualsSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ProtoId<ShaderPrototype> Pot = "WGProteanBodyPot";
    private static readonly ProtoId<ShaderPrototype> Quicksilver = "WGProteanBodyQuicksilver";
    private static readonly ProtoId<ShaderPrototype> Swarm = "WGProteanBodySwarm";

    /// <summary>Steps between whole and about to collapse; each has an instance of its own.</summary>
    private const int HurtSteps = 5;

    /// <summary>Damage that collapses a Protean, where its thresholds aren't known.</summary>
    private const float CollapseDamage = 75f;

    /// <summary>Share of the body that sparkles during a shimmer.</summary>
    private const float Glitter = 0.08f;

    /// <summary>The moment held with reduced motion: two of the pot's faces are up.</summary>
    private const float StillTime = 3f;

    /// <summary>The shaders' clock starts over after this many seconds, before it loses precision.</summary>
    private const double ClockLength = 3600;

    private readonly Dictionary<(ProtoId<ShaderPrototype> Look, int Hurt, bool Glitter), ShaderInstance> _shaders = new();
    private bool _enabled;
    private bool _still;
    private float _time = StillTime;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGProteanComponent, GenitalPreviewProfileLoadedEvent>(OnDollLoaded);
        SubscribeLocalEvent<WGProteanPartComponent, ComponentStartup>(OnPartStartup);
        SubscribeLocalEvent<WGProteanPartComponent, AfterAutoHandleStateEvent>(OnPartState);
        Subs.CVar(_cfg, WGProteanCVars.GooShader, value => _enabled = value, true);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var shader in _shaders.Values)
        {
            shader.Dispose();
        }

        _shaders.Clear();
    }

    /// <summary>The creator's doll has nobody to send it the player's picks.</summary>
    private void OnDollLoaded(Entity<WGProteanComponent> ent, ref GenitalPreviewProfileLoadedEvent args)
    {
        if (!IsClientSide(ent))
            return;

        ent.Comp.Accent = args.Profile.ProteanAccent ?? WGProteanComponent.DefaultAccent;
        ent.Comp.Look = args.Profile.ProteanBody;
    }

    /// <summary>Notes which markings are underwear, which is cloth on anyone.</summary>
    private void OnMarkingsApplied(Entity<WGProteanComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        var visuals = EnsureComp<WGProteanVisualsComponent>(ent);
        visuals.Version++;
        visuals.Underwear.Clear();
        if (!TryComp(ent, out HumanoidAppearanceComponent? humanoid))
            return;

        foreach (var category in new[] { MarkingCategories.UndergarmentTop, MarkingCategories.UndergarmentBottom, MarkingCategories.UndergarmentSocks })
        {
            if (!humanoid.MarkingSet.Markings.TryGetValue(category, out var worn))
                continue;

            foreach (var marking in worn)
            {
                if (!_markings.TryGetMarking(marking, out var prototype))
                    continue;

                foreach (var sprite in prototype.Sprites)
                {
                    if (sprite is SpriteSpecifier.Rsi rsi)
                        visuals.Underwear.Add($"{prototype.ID}-{rsi.RsiState}");
                }
            }
        }
    }

    private void OnPartStartup(Entity<WGProteanPartComponent> ent, ref ComponentStartup args)
    {
        Tint(ent);
    }

    private void OnPartState(Entity<WGProteanPartComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Tint(ent);
    }

    /// <summary>Colours something split off a Protean.</summary>
    public void Tint(Entity<WGProteanPartComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        if (_sprite.LayerMapTryGet((ent, sprite), WGProteanPartLayers.Body, out var body, false))
            _sprite.LayerSetColor((ent, sprite), body, ent.Comp.Body);

        if (_sprite.LayerMapTryGet((ent, sprite), WGProteanPartLayers.Light, out var light, false))
            _sprite.LayerSetColor((ent, sprite), light, ent.Comp.Accent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var time = _still ? StillTime : (float) (_timing.RealTime.TotalSeconds % ClockLength);
        if (!MathHelper.CloseTo(time, _time))
        {
            _time = time;
            foreach (var shader in _shaders.Values)
            {
                shader.SetParameter("time", time);
            }
        }

        var query = EntityQueryEnumerator<WGProteanComponent, HumanoidAppearanceComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var protean, out var humanoid, out var sprite))
        {
            TreatBody((uid, sprite), protean, humanoid);
        }

        var parts = EntityQueryEnumerator<WGProteanPartComponent, SpriteComponent>();
        while (parts.MoveNext(out var uid, out var part, out var sprite))
        {
            if (part.Treated && _sprite.LayerMapTryGet((uid, sprite), WGProteanPartLayers.Body, out var body, false))
                Treat((uid, sprite), body, ShaderOf(uid, part.Look, false));
        }
    }

    /// <summary>Other systems make these layers anew as they please, so each is looked at every frame.</summary>
    private void TreatBody(Entity<SpriteComponent?> sprite, WGProteanComponent protean, HumanoidAppearanceComponent humanoid)
    {
        var shader = ShaderOf(sprite, protean.Look, _timing.CurTime < protean.ShimmerUntil);
        foreach (var layer in humanoid.BaseLayers.Keys)
        {
            if (_sprite.LayerMapTryGet(sprite, layer, out var index, false))
                Treat(sprite, index, shader);
        }

        var underwear = CompOrNull<WGProteanVisualsComponent>(sprite)?.Underwear;
        foreach (var key in humanoid.ClientMarkingLayers)
        {
            if (underwear?.Contains(key) != true)
                Treat(sprite, key, shader);
        }

        foreach (var key in humanoid.ClientCustomMarkingLayers)
        {
            Treat(sprite, key, shader);
        }

        foreach (var key in GenitalsVisualizerSystem.LayerKeys)
        {
            Treat(sprite, key, shader);
        }

        foreach (var key in _bodies.BodyLayers(sprite))
        {
            Treat(sprite, key, shader);
        }
    }

    /// <summary>Draws a layer of someone else's sprite as part of this Protean's body.</summary>
    public void TreatAs(Entity<SpriteComponent?> sprite, string key, Entity<WGProteanComponent> protean)
    {
        Treat(sprite, key, ShaderOf(protean, protean.Comp.Look, _timing.CurTime < protean.Comp.ShimmerUntil));
    }

    private void Treat(Entity<SpriteComponent?> sprite, string key, (ShaderInstance Shader, string Id)? shader)
    {
        if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
            Treat(sprite, index, shader);
    }

    /// <summary>Puts the shader on a layer, or takes it off. A layer another system gave a shader keeps that one.</summary>
    private void Treat(Entity<SpriteComponent?> sprite, int index, (ShaderInstance Shader, string Id)? shader)
    {
        if (sprite.Comp is not { } comp || !_sprite.TryGetLayer(sprite, index, out var layer, false) || layer.CopyToShaderParameters != null)
            return;

        var ours = layer.ShaderPrototype is { } id && (id == Pot || id == Quicksilver || id == Swarm);
        if (!ours && (layer.Shader != null || layer.ShaderPrototype != null))
            return;

        if (shader is { } look)
        {
            if (layer.Shader != look.Shader)
                comp.LayerSetShader(index, look.Shader, look.Id);
        }
        else if (ours)
        {
            comp.LayerSetShader(index, (ShaderInstance?) null);
        }
    }

    /// <summary>The shared instance for a look at the damage this entity carries; null while the shaders are turned off.</summary>
    private (ShaderInstance Shader, string Id)? ShaderOf(EntityUid uid, WGProteanBody look, bool glitter)
    {
        if (!_enabled)
            return null;

        var limit = _thresholds.TryGetIncapThreshold(uid, out var threshold) && threshold > 0 ? threshold.Value.Float() : CollapseDamage;
        var damage = CompOrNull<DamageableComponent>(uid)?.TotalDamage.Float() ?? 0f;
        var hurt = (int) MathF.Round(Math.Clamp(damage / limit, 0f, 1f) * HurtSteps);
        var id = look switch
        {
            WGProteanBody.Quicksilver => Quicksilver,
            WGProteanBody.Swarm => Swarm,
            _ => Pot,
        };

        if (_shaders.TryGetValue((id, hurt, glitter), out var shader))
            return (shader, id.Id);

        shader = _proto.Index(id).InstanceUnique();
        shader.SetParameter("hurt", (float) hurt / HurtSteps);
        shader.SetParameter("time", _time);
        shader.SetParameter("glitter", glitter ? Glitter : 0f);
        _shaders[(id, hurt, glitter)] = shader;
        return (shader, id.Id);
    }
}

/// <summary>What a Protean's body was last drawn with.</summary>
[RegisterComponent]
public sealed partial class WGProteanVisualsComponent : Component
{
    /// <summary>Goes up each time the body's markings are drawn anew.</summary>
    [ViewVariables]
    public int Version;

    /// <summary>Marking layers that are underwear.</summary>
    [ViewVariables]
    public readonly HashSet<string> Underwear = new();
}
