using System.Numerics;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.People;

/// <summary>What is drawn over one of the Shard's people.</summary>
public enum WGPilgrimLayer : byte
{
    Eyes,

    /// <summary>What they have with them for the feast, and the flame of it.</summary>
    Feast,
    Flame,
}

/// <summary>What is seen of the Shard's people: two points of light in the hood once their eyes are open, and how they kneel.</summary>
public sealed partial class WGPilgrimVisualsSystem : EntitySystem
{
    /// <summary>How far down somebody kneels, as a share of a tile; as much is cut off below the hem.</summary>
    private const float Kneels = 0.22f;

    private const string KneelPass = "WGCathedralKneel";

    private static readonly ResPath Feasts = new("/Textures/_WG/Cathedral/Clothing/feast.rsi");
    private static readonly SpriteSpecifier.Rsi Eyes = new(new ResPath("/Textures/_WG/Cathedral/Clothing/eyes_open.rsi"), "open");
    private static readonly ProtoId<ShaderPrototype> Cut = "WGCathedralKneel";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private WGFeastWorn _worn;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPilgrimComponent, ComponentStartup>((uid, comp, _) => Show((uid, comp)));
        SubscribeLocalEvent<WGPilgrimComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGHushedComponent, ComponentStartup>((uid, _, _) => Wear(uid, WGFeastWorn.Hand));
        SubscribeLocalEvent<WGHushedComponent, ComponentShutdown>((uid, _, _) => Wear(uid, TryComp<WGPilgrimComponent>(uid, out var pilgrim) ? Worn(pilgrim) : WGFeastWorn.None));
    }

    /// <summary>Puts what they have with them for a feast on all of the Shard's people who are in sight.</summary>
    public void WearAll(WGFeastWorn worn)
    {
        _worn = worn;
        var pilgrims = EntityQueryEnumerator<WGPilgrimComponent>();
        while (pilgrims.MoveNext(out var uid, out var pilgrim))
        {
            Show((uid, pilgrim));
        }
    }

    private WGFeastWorn Worn(WGPilgrimComponent pilgrim) => _worn == WGFeastWorn.None && pilgrim.Candle ? WGFeastWorn.Bowl : _worn;

    /// <summary>Puts a hand to somebody's mouth, a paper face on them or a bowl in their hands, or takes it off.</summary>
    private void Wear(EntityUid uid, WGFeastWorn worn)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || worn == WGFeastWorn.None && !_sprites.LayerMapTryGet((uid, sprite), WGPilgrimLayer.Feast, out _, false))
            return;

        var body = (uid, sprite);
        if (!_sprites.LayerMapTryGet(body!, WGPilgrimLayer.Feast, out var layer, false))
        {
            layer = _sprites.AddLayer(body!, new SpriteSpecifier.Rsi(Feasts, "hand"));
            _sprites.LayerMapSet(body!, WGPilgrimLayer.Feast, layer);
            var lit = _sprites.AddLayer(body!, new SpriteSpecifier.Rsi(Feasts, "bowl-lit"));
            _sprites.LayerMapSet(body!, WGPilgrimLayer.Flame, lit);
            sprite.LayerSetShader(lit, "unshaded");
        }

        _sprites.LayerSetVisible(body!, layer, worn != WGFeastWorn.None);
        _sprites.LayerSetVisible(body!, WGPilgrimLayer.Flame, worn == WGFeastWorn.Bowl);
        if (worn == WGFeastWorn.None)
            return;

        _sprites.LayerSetRsiState(body!, layer, worn switch
        {
            WGFeastWorn.Mask => "mask",
            WGFeastWorn.Bowl => "bowl",
            _ => "hand",
        });
        var skin = worn == WGFeastWorn.Hand && TryComp<HumanoidAppearanceComponent>(uid, out var looks) ? looks.SkinColor : Color.White;
        // To shut eyes it may be gone (WGTwofoldSystem), and it stays gone.
        _sprites.LayerSetColor(body!, layer, skin.WithAlpha(_sprites.TryGetLayer(body!, layer, out var had, false) ? had.Color.A : 1f));
    }

    private void OnState(Entity<WGPilgrimComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        // The first state comes before the sprite is there to be changed; startup shows that one.
        if (ent.Comp.Running)
            Show(ent);
    }

    /// <summary>How far one of them is drawn from where they stand.</summary>
    public Vector2 Offset(WGPilgrimComponent pilgrim)
    {
        return pilgrim.Kneeling ? new Vector2(0f, -Kneels) : Vector2.Zero;
    }

    /// <summary>Puts all that they have besides their clothes on somebody who has just been dressed.</summary>
    public void Show(EntityUid uid)
    {
        if (TryComp<WGPilgrimComponent>(uid, out var pilgrim))
            Show((uid, pilgrim));
    }

    /// <summary>Puts the two points of light in the hood of somebody in the pews, turned as their head is, or puts them out.</summary>
    public void Open(Entity<SpriteComponent?> body, bool open, SpriteComponent.DirectionOffset way)
    {
        if (body.Comp is not { } sprite || !open && !_sprites.LayerMapTryGet(body, WGPilgrimLayer.Eyes, out _, false))
            return;

        var eyes = EyesOf((body, sprite));
        _sprites.LayerSetVisible(body, eyes, open);
        _sprites.LayerSetDirOffset(body, eyes, way);
    }

    private int EyesOf(Entity<SpriteComponent> body)
    {
        if (_sprites.LayerMapTryGet(body.AsNullable(), WGPilgrimLayer.Eyes, out var eyes, false))
            return eyes;

        eyes = _sprites.AddLayer(body.AsNullable(), Eyes);
        _sprites.LayerMapSet(body.AsNullable(), WGPilgrimLayer.Eyes, eyes);
        body.Comp.LayerSetShader(eyes, "unshaded");
        return eyes;
    }

    private void Show(Entity<WGPilgrimComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var body = (ent.Owner, sprite);
        _sprites.LayerSetVisible(body!, EyesOf(body), ent.Comp.EyesOpen);
        var worn = HasComp<WGHushedComponent>(ent) ? WGFeastWorn.Hand : Worn(ent.Comp);
        Wear(ent, worn);
        if (TryComp<PointLightComponent>(ent, out var light))
            _lights.SetEnabled(ent, worn == WGFeastWorn.Bowl, light);
        _sprites.SetOffset(body!, Offset(ent.Comp));
        if (ent.Comp.Kneeling)
            _sprites.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(KneelPass, _proto.Index(Cut).Instance()));
        else
            _sprites.RemovePostShader(sprite, KneelPass);
    }
}
