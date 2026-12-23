using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceProtogen;

/// <summary>Raised on a humanoid when clothing hid or showed one of its layers here, ahead of the server.</summary>
[ByRefEvent]
public readonly record struct WGLayerRedrawnEvent(HumanoidVisualLayers Layer);

/// <summary>
/// Draws what a visor shows. A visor the player made has a sprite for each mood in place of its marking; any other has
/// the layer of its marking colored. Also opens the wheel of moods.
/// </summary>
public sealed partial class WGProtogenVisorSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IClyde _display = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The layers of a visor the player made.</summary>
    public const string LitLayer = "wg-visor-lit";
    public const string GlowLayer = "wg-visor-glow";

    /// <summary>The layers of a visor on a custom body, for each depth its part can be drawn at.</summary>
    public static readonly (string Lit, string Glow)[] BodyLayers =
    {
        ("behind-" + LitLayer, "behind-" + GlowLayer),
        ("body-" + LitLayer, "body-" + GlowLayer),
        ("front-" + LitLayer, "front-" + GlowLayer),
    };

    // A sprite of the visor is as large as a body's, drawn at half the size over the top half of it.
    private static readonly Vector2 OwnScale = new(0.5f, 0.5f);
    private static readonly Vector2 OwnOffset = new(0f, 0.25f);

    private static readonly Color Glow = Color.FromHex("#86d6cc");
    private static readonly Color Static = Color.FromHex("#a9b0b8");

    /// <summary>How much an effect can brighten a visor the player made.</summary>
    private const float OwnLight = 1.5f;

    private WGVisorSprites _sprites = default!;
    private bool _still;
    private WGVisorMoodWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        _sprites = new WGVisorSprites(_prototypes, BodyRigResources.For(_resources), _clicks, Log);
        SubscribeLocalEvent<WGProtogenVisorComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGProtogenVisorComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGProtogenVisorComponent, WGLayerRedrawnEvent>(OnLayerRedrawn);
        SubscribeLocalEvent<WGProtogenVisorComponent, BodyRigVisorMovedEvent>(OnVisorMoved);
        SubscribeLocalEvent<WGProtogenVisorComponent, WGVisorMoodActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
        Subs.CVar(_cfg, CCVars.ReducedMotion, SetStill, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
        _sprites.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            if (visor.Effect != WGVisorEffect.None)
                Draw((uid, visor));
        }
    }

    /// <summary>Shows a mood on a body only this client has, such as the doll of the character creator.</summary>
    public void Preview(EntityUid uid, ProtoId<WGVisorMoodPrototype>? mood)
    {
        if (!IsClientSide(uid) || !TryComp<WGProtogenVisorComponent>(uid, out var visor))
            return;

        visor.Shown = mood == visor.RestMood ? null : mood;
        Draw((uid, visor));
    }

    private void SetStill(bool still)
    {
        _still = still;
        DrawAll();
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<WGVisorMoodPrototype>() && !args.WasModified<WGVisorGlyphPrototype>()
            && !args.WasModified<WGVisorOutlinePrototype>() && !args.WasModified<WGVisorHeadPrototype>())
            return;

        _sprites.Clear();
        DrawAll();
    }

    private void DrawAll()
    {
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            Draw((uid, visor));
        }
    }

    private void OnState(Entity<WGProtogenVisorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    /// <summary>Every rebuild of the markings puts the character's own colours back.</summary>
    private void OnMarkingsApplied(Entity<WGProtogenVisorComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Draw(ent, true);
    }

    private void OnLayerRedrawn(Entity<WGProtogenVisorComponent> ent, ref WGLayerRedrawnEvent args)
    {
        if (args.Layer is HumanoidVisualLayers.Snout or HumanoidVisualLayers.Eyes)
            Draw(ent);
    }

    private void OnVisorMoved(Entity<WGProtogenVisorComponent> ent, ref BodyRigVisorMovedEvent args)
    {
        // Only layers that are there already are moved. A body put on just now gets them after its markings.
        if (TryComp<SpriteComponent>(ent, out var sprite) && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            DrawOnBody((ent.Owner, ent.Comp, humanoid, sprite), false);
    }

    private void Draw(Entity<WGProtogenVisorComponent> ent, bool rebuilt = false)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body = (ent.Owner, ent.Comp, humanoid, sprite);
        // The layers of a custom body are made anew, so what lies on them is too.
        if (rebuilt)
            RemoveBodyLayers((ent.Owner, sprite));

        if (_bodies.IsWorn(ent))
        {
            SetOwnVisible(body, false);
            DrawOnBody(body, true);
            return;
        }

        if (OwnSprite(ent, humanoid) is { } own)
        {
            DrawOwn(body, own);
            return;
        }

        SetOwnVisible(body, false);
        ColourMarkings(body);
    }

    /// <summary>
    /// Draws the face over the part of a custom body that is its visor, cut to what shows of it. A body without one shows
    /// no visor.
    /// </summary>
    /// <param name="add">Whether layers it doesn't have yet are added.</param>
    private void DrawOnBody(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body, bool add)
    {
        var (uid, visor, humanoid, sprite) = body;
        if (!_bodies.TryGetVisor(uid, humanoid.Visor.Length > 0, out var place))
            return;

        var own = place.Cut != null
            && !WGVisorParts.IsUnderHeadgear(place.Variant.Rig, place.Part, humanoid)
            && _prototypes.TryIndex(visor.Shown ?? visor.RestMood, out var mood)
                ? _sprites.OnBody(humanoid.Visor, mood, place.Cut, _still, visor.Effect != WGVisorEffect.None)
                : null;

        var tint = Animate(visor.Effect, Color.White, OwnLight, true);
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            var shown = own != null && depth == place.Depth;
            var (lit, glow) = BodyLayers[(int) depth];
            if (shown && add && !_sprite.LayerMapTryGet((uid, sprite), lit, out _, false)
                && _bodies.TryGetTop((uid, sprite), depth, out var top))
            {
                AddLayer((uid, sprite), lit, own!.Lit, top + 1);
                AddLayer((uid, sprite), glow, own!.Glow, top + 2);
            }

            foreach (var (key, rsi) in new[] { (lit, own?.Lit), (glow, own?.Glow) })
            {
                if (!_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
                    continue;

                _sprite.LayerSetVisible(layer, shown);
                if (!shown || rsi == null)
                    continue;

                SetRsi(layer, rsi);
                _sprite.LayerSetScale(layer, Vector2.One / place.Cut!.Detail);
                _sprite.LayerSetOffset(layer, place.Offset);
                _sprite.LayerSetColor(layer, tint);
            }
        }
    }

    private void RemoveBodyLayers(Entity<SpriteComponent> ent)
    {
        foreach (var (lit, glow) in BodyLayers)
        {
            _sprite.RemoveLayer(ent.AsNullable(), lit, false);
            _sprite.RemoveLayer(ent.AsNullable(), glow, false);
        }
    }

    /// <summary>The sprite of the visor the player made, in the mood it shows. Null when they made none.</summary>
    private WGVisorSprite? OwnSprite(WGProtogenVisorComponent visor, HumanoidAppearanceComponent humanoid)
    {
        return humanoid.Visor.Length > 0
            && _prototypes.TryIndex(visor.Shown ?? visor.RestMood, out var mood)
            && _prototypes.TryIndex(visor.Head, out var head)
                ? _sprites.OnHead(humanoid.Visor, mood, head, _still)
                : null;
    }

    /// <summary>Draws the visor the player made on the Protogen's own head.</summary>
    private void DrawOwn(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body, WGVisorSprite own)
    {
        var (uid, visor, humanoid, sprite) = body;
        var shown = !humanoid.HiddenLayers.ContainsKey(HumanoidVisualLayers.Snout) && !humanoid.PermanentlyHidden.Contains(HumanoidVisualLayers.Snout);
        var above = _sprite.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Snout, out var snout, false) ? snout : -1;

        // It takes the place of the visor marking, which is put back by the next rebuild once there is no such visor.
        if (humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Snout, out var worn))
        {
            foreach (var marking in worn)
            {
                if (!_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto))
                    continue;

                var replaced = visor.Art.ContainsKey(marking.MarkingId);
                shown &= !replaced || marking.Visible;
                foreach (var state in proto.Sprites.OfType<SpriteSpecifier.Rsi>())
                {
                    if (!_sprite.LayerMapTryGet((uid, sprite), $"{proto.ID}-{state.RsiState}", out var layer, false))
                        continue;

                    above = Math.Max(above, layer);
                    if (replaced)
                        _sprite.LayerSetVisible((uid, sprite), layer, false);
                }
            }
        }

        if (above < 0)
            return;

        SetOwnLayer((uid, sprite), LitLayer, own.Lit, above + 1);
        SetOwnLayer((uid, sprite), GlowLayer, own.Glow, above + 2);
        SetOwnVisible(body, shown);
        if (!shown)
            return;

        // Any eyes are on the screen.
        if (_sprite.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Eyes, out var eyes, false))
            _sprite.LayerSetVisible((uid, sprite), eyes, false);

        var tint = Animate(visor.Effect, Color.White, OwnLight, true);
        _sprite.LayerSetColor((uid, sprite), LitLayer, tint);
        _sprite.LayerSetColor((uid, sprite), GlowLayer, tint);
    }

    private void SetOwnLayer(Entity<SpriteComponent> ent, string key, RSI rsi, int index)
    {
        if (_sprite.TryGetLayer(ent.AsNullable(), key, out var layer, false))
        {
            SetRsi(layer, rsi);
            return;
        }

        var added = AddLayer(ent, key, rsi, index);
        _sprite.LayerSetScale(ent.AsNullable(), added, OwnScale);
        _sprite.LayerSetOffset(ent.AsNullable(), added, OwnOffset);
    }

    private int AddLayer(Entity<SpriteComponent> ent, string key, RSI rsi, int index)
    {
        var added = _sprite.AddRsiLayer(ent.AsNullable(), WGVisorSprites.State, rsi, Math.Min(index, ent.Comp.AllLayers.Count()));
        _sprite.LayerMapSet(ent.AsNullable(), key, added);
        if (key.EndsWith(GlowLayer, StringComparison.Ordinal))
            ent.Comp.LayerSetShader(added, SpriteSystem.UnshadedId.Id);
        return added;
    }

    private void SetRsi(SpriteComponent.Layer layer, RSI rsi)
    {
        if (layer.RSI == rsi)
            return;

        _sprite.LayerSetRsi(layer, rsi, WGVisorSprites.State);
        _sprite.LayerSetAnimationTime(layer, 0f);
    }

    private void SetOwnVisible(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body, bool visible)
    {
        foreach (var key in new[] { LitLayer, GlowLayer })
        {
            if (_sprite.LayerMapTryGet((body.Owner, body.Comp3), key, out var layer, false))
                _sprite.LayerSetVisible((body.Owner, body.Comp3), layer, visible);
        }
    }

    private void ColourMarkings(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body)
    {
        var (uid, visor, humanoid, sprite) = body;
        if (!humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Snout, out var worn))
            return;

        foreach (var marking in worn)
        {
            if (!visor.Art.TryGetValue(marking.MarkingId, out var art)
                || !_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto)
                || !_sprite.LayerMapTryGet((uid, sprite), $"{proto.ID}-{art.State}", out var layer, false))
                continue;

            var index = proto.Sprites.FindIndex(state => state is SpriteSpecifier.Rsi rsi && rsi.RsiState == art.State);
            var own = index >= 0 && index < marking.MarkingColors.Count ? marking.MarkingColors[index] : Color.White;
            var tint = own;
            if (visor.Shown is { } id && _prototypes.TryIndex(id, out var mood))
                tint = mood.Color is { } colour ? Lit(colour, art.Light) : Lit(own, mood.Dim);

            _sprite.LayerSetColor((uid, sprite), layer, Animate(visor.Effect, tint, art.Light, false).WithAlpha(own.A));
        }
    }

    /// <summary>The colour of the screen now. The steps of a flicker are half a second or longer, so nothing flashes.</summary>
    private Color Animate(WGVisorEffect effect, Color tint, float light, bool own)
    {
        var time = _timing.RealTime.TotalSeconds;
        switch (effect)
        {
            case WGVisorEffect.Shimmer:
                var hue = _still ? 0.5f : (float) (time / 14 % 1);
                return Lit(Color.FromHsv(new Vector4(hue, 0.4f, 0.95f, 1f)), light);
            case WGVisorEffect.Sparks:
                var spark = (long) (time / 0.7) * 7 % 5;
                return !_still && spark < 2 ? Color.InterpolateBetween(tint, Lit(Color.White, light), 0.35f) : tint;
            case WGVisorEffect.Pulse:
                var glow = _still ? 0.5f : (float) (0.5 - 0.5 * Math.Cos(time * Math.Tau / 5));
                return Color.InterpolateBetween(tint, Lit(Glow, light), glow * 0.8f);
            case WGVisorEffect.Glitch:
                if (!_still && (long) (time / 0.6) % 2 != 0)
                    return tint;

                // A marking turns to grey static. A face drops out.
                return own ? Lit(Static, 0.4f) : Lit(Static, light);
            default:
                return tint;
        }
    }

    private static Color Lit(Color colour, float light)
    {
        return new Color(colour.R * light, colour.G * light, colour.B * light, colour.A);
    }

    private void OnOpenWheel(Entity<WGProtogenVisorComponent> ent, ref WGVisorMoodActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var moods = _prototypes.EnumeratePrototypes<WGVisorMoodPrototype>().Where(mood => mood.Name != null).OrderBy(mood => mood.Order).ToList();
        var wheel = new WGVisorMoodWheel(moods, ent.Comp.Shown);
        wheel.OnPicked += option => RaiseNetworkEvent(new WGPickVisorMoodMessage { Mood = option < moods.Count ? moods[option].ID : null });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }
}
