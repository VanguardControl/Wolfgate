using Content.Client.DisplacementMap;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Strain;

/// <summary>Shows resonance burn: cracks of colour on the Esper's own screen, and veins at their temples to anyone close by.</summary>
public sealed partial class WGPsionicBleedSystem : EntitySystem
{
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The key of the layer on a burnt Esper's sprite.</summary>
    public const string Layer = "wg-psionic-bleed";

    /// <summary>Close enough to see somebody's temples, in tiles: as far as an examination goes into detail.</summary>
    private const float Close = 3f;
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.25);
    private static readonly SpriteSpecifier Veins = new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Psionics/Handler/bleed.rsi"), "temples");
    private static readonly Color Ash = Color.FromHex("#8A8A90");

    /// <summary>What is worn over the temples. The veins go under the first of these a body has.</summary>
    private static readonly string[] Over = { "balaclava", "mask", "head" };

    private TimeSpan _nextLook;

    /// <summary>The cracks on this player's own screen.</summary>
    public WGPsionicBleedOverlay Overlay { get; private set; } = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicBleedComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGPsionicBleedComponent, ComponentShutdown>(OnShutdown);
        Overlay = new WGPsionicBleedOverlay();
        _overlays.AddOverlay(Overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => Overlay.Still = still, true);
        Subs.CVar(_cfg, WGPsionicsCVars.BleedVisual, wanted => Overlay.Wanted = wanted, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(Overlay);
    }

    /// <summary>Whether the veins can be made out from where this player stands.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_timing.RealTime < _nextLook)
            return;

        _nextLook = _timing.RealTime + LookEvery;
        var query = EntityQueryEnumerator<WGPsionicBleedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
        {
            if (_sprite.LayerMapTryGet((uid, sprite), Layer, out var index, false))
                _sprite.LayerSetVisible((uid, sprite), index, Near(uid));
        }
    }

    private bool Near(EntityUid uid)
    {
        return _player.LocalEntity is { } local
               && (local == uid || _transform.InRange(Transform(local).Coordinates, Transform(uid).Coordinates, Close));
    }

    private void OnState(Entity<WGPsionicBleedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !HasComp<HumanoidAppearanceComponent>(ent))
            return;

        if (!_sprite.LayerMapTryGet((ent, sprite), Layer, out var index, false))
            index = Add((ent, sprite));

        var alpha = 0.35f + 0.2f * Math.Clamp(ent.Comp.Grade, 1, 3);
        _sprite.LayerSetColor((ent, sprite), index, (ent.Comp.Ash ? Ash : ent.Comp.Colour).WithAlpha(alpha));
        _sprite.LayerSetVisible((ent, sprite), index, Near(ent));
    }

    /// <summary>Adds the layer beneath anything worn on the face or head, bent to the species' own head as a hat would be.</summary>
    private int Add(Entity<SpriteComponent> ent)
    {
        int? under = null;
        foreach (var slot in Over)
        {
            if (!_sprite.LayerMapTryGet((ent, ent.Comp), slot, out var at, false))
                continue;

            under = at;
            break;
        }

        var index = _sprite.AddLayer((ent, ent.Comp), Veins, under);
        _sprite.LayerMapSet((ent, ent.Comp), Layer, index);
        ent.Comp.LayerSetShader(index, SpriteSystem.UnshadedId.Id);
        if (TryComp<InventoryComponent>(ent, out var inventory) && inventory.Displacements.GetValueOrDefault("head") is { } head)
            _displacement.TryAddDisplacement(head, ent.Comp, index, Layer, new HashSet<string>());

        return _sprite.LayerMapTryGet((ent, ent.Comp), Layer, out var where, false) ? where : index;
    }

    private void OnShutdown(Entity<WGPsionicBleedComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.RemoveLayer((ent, sprite), Layer, false);
        _sprite.RemoveLayer((ent, sprite), $"{Layer}-displacement", false);
    }
}
