using Content.Client._Crescent.SpaceBiomes;
using Content.Client._WG.Noise;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Undertow;

/// <summary>Draws extra marks on the Look view: minds, Seams, whatever another part of the module shows there.</summary>
public delegate void WGUndertowDrawHandler(DrawingHandleWorld handle, Box2Rotated bounds, MapId map);

/// <summary>
/// The Undertow on this client: the Look view and its quiet, sunk psions as dark shapes rimmed in their colour, the
/// muffled world while sunk, and the silence of the Deep.
/// </summary>
public sealed partial class WGPsionicLookSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;

    private static readonly ProtoId<ShaderPrototype> SunkShader = "WGPsionicSunkRim";
    private const string SunkShaderKey = "wg-psionics-sunk";
    private const string LookKey = "psionics-look";
    private const string SunkKey = "psionics-sunk";
    private const string DeepKey = "psionics-deep";

    /// <summary>How much of the mix is left while looking, and while sunk.</summary>
    private const float LookGain = 0.3f;
    private const float SunkGain = 0.35f;

    private WGPsionicLookOverlay _look = default!;
    private WGPsionicDeepOverlay _deep = default!;
    private float _lookFactor = 1f;

    /// <summary>The psions in sight, as the server last said.</summary>
    public readonly List<WGUndertowGlow> Glows = new();

    /// <summary>Disturbances near enough to see, with when this client heard of them.</summary>
    public readonly List<(WGUndertowRipple Ripple, TimeSpan Heard)> Ripples = new();

    /// <summary>Whether the local player is looking into the Undertow.</summary>
    public bool Looking { get; private set; }

    /// <summary>The Esper's eyes are shut, and what Sense finds is drawn there instead (<see cref="Mind.WGPsionicMindOverlay"/>).</summary>
    internal bool Covered;

    /// <summary>Raised each frame the Look view is drawn, in world space, after the psions and the weather.</summary>
    public event WGUndertowDrawHandler? DrawExtra;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicUndertowSightEvent>(OnSight);
        SubscribeNetworkEvent<WGPsionicUndertowRippleEvent>(OnRipples);
        SubscribeLocalEvent<WGPsionicSunkComponent, ComponentStartup>(OnSunkStartup);
        SubscribeLocalEvent<WGPsionicSunkComponent, AfterAutoHandleStateEvent>(OnSunkState);
        SubscribeLocalEvent<WGPsionicSunkComponent, ComponentShutdown>(OnSunkShutdown);
        SubscribeLocalEvent<SpaceBiomeSwapMessage>(OnBiome, after: new[] { typeof(SpaceTextDisplaySystem) });
        _look = new WGPsionicLookOverlay(this);
        DrawExtra += DrawFields;
        _deep = new WGPsionicDeepOverlay();
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced =>
        {
            _look.Still = reduced;
            _deep.Still = reduced;
        }, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        DrawExtra -= DrawFields;
        _overlays.RemoveOverlay(_look);
        _overlays.RemoveOverlay(_deep);
        _gain.Clear(LookKey);
        _gain.Clear(SunkKey);
        _gain.Clear(DeepKey);
    }

    internal void InvokeDrawExtra(DrawingHandleWorld handle, Box2Rotated bounds, MapId map)
    {
        DrawExtra?.Invoke(handle, bounds, map);
    }

    private void OnSight(WGPsionicUndertowSightEvent ev)
    {
        Glows.Clear();
        Glows.AddRange(ev.Glows);
        _sample = ev.Field;
        _sampleUntil = _timing.RealTime + TimeSpan.FromSeconds(1.25);
    }

    private void OnRipples(WGPsionicUndertowRippleEvent ev)
    {
        var now = _timing.RealTime;
        foreach (var ripple in ev.Ripples)
        {
            Ripples.Add((ripple, now));
        }

        if (Ripples.Count > 128)
            Ripples.RemoveRange(0, Ripples.Count - 128);
    }

    /// <summary>The Deep's biome holds Fluent keys, which the banner would show as they are: it is given the words instead.</summary>
    private void OnBiome(ref SpaceBiomeSwapMessage ev)
    {
        if (ev.Id != WGPsionicDeepMapComponent.Biome || !_overlays.TryGetOverlay<SpaceBiomeTextOverlay>(out var banner))
            return;

        var biome = _proto.Index(ev.Id);
        banner.Text = Loc.GetString(biome.Name);
        banner.TextDescription = Loc.GetString(biome.Description);
        banner.CharInterval = TimeSpan.FromSeconds(2f / banner.Text.Length);
        banner.CharIntervalDescription = TimeSpan.FromSeconds(2f / banner.TextDescription.Length);
    }

    private void OnSunkStartup(Entity<WGPsionicSunkComponent> ent, ref ComponentStartup args)
    {
        SetSunkShader(ent);
    }

    private void OnSunkState(Entity<WGPsionicSunkComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        // Somebody who was sunk before they came into view has no sprite yet, and gets it on startup.
        if (ent.Comp.Running)
            SetSunkShader(ent);
    }

    private void OnSunkShutdown(Entity<WGPsionicSunkComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemovePostShader(sprite, SunkShaderKey);
    }

    /// <summary>Psion eyes see the sunk as dark shapes rimmed in their own colour.</summary>
    private void SetSunkShader(Entity<WGPsionicSunkComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var shader = _proto.Index(SunkShader).InstanceUnique();
        shader.SetParameter("rim", ent.Comp.Colour);
        _sprite.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(SunkShaderKey, shader));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var local = _player.LocalEntity;
        var looking = local != null && HasComp<WGPsionicLookingComponent>(local);
        if (looking != Looking)
        {
            Looking = looking;
            if (looking)
            {
                _look.Begin();
                _overlays.AddOverlay(_look);
            }
            else
            {
                _overlays.RemoveOverlay(_look);
                _sample = null;
                Glows.Clear();
                Ripples.Clear();
            }
        }

        var target = looking ? LookGain : 1f;
        var step = frameTime * 2f;
        _lookFactor = _lookFactor < target ? Math.Min(target, _lookFactor + step) : Math.Max(target, _lookFactor - step);
        _gain.Set(LookKey, _lookFactor);
        _gain.Set(SunkKey, local != null && HasComp<WGPsionicSunkComponent>(local) ? SunkGain : 1f);

        var inDeep = local != null
                     && TryComp(local, out TransformComponent? xform)
                     && HasComp<WGPsionicDeepMapComponent>(xform.MapUid);
        _gain.Set(DeepKey, inDeep ? 0f : 1f);
        if (inDeep && !_overlays.HasOverlay<WGPsionicDeepOverlay>())
            _overlays.AddOverlay(_deep);
        else if (!inDeep && _overlays.HasOverlay<WGPsionicDeepOverlay>())
            _overlays.RemoveOverlay(_deep);
    }
}
