using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Shared._WG.Psionics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>
/// The water under a shrine, what it mirrors, what goes by underneath, and the lanterns on it. The shrine itself is an
/// ordinary sprite.
/// </summary>
public sealed partial class WGPsionicShrineOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _cache = default!;

    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly ResPath Mirror = new("/Textures/_WG/Psionics/Structures/shrine_mirror.png");
    private static readonly ResPath Lantern = new("/Textures/_WG/Psionics/Structures/shrine_lantern.rsi");

    /// <summary>The water in tiles from the middle of the shrine, y up: 416 by 300 game pixels, as the shader has it.</summary>
    private static readonly Box2 Sea = Box2.FromDimensions(new Vector2(-208f, -124f) / EyeManager.PixelsPerMeter, new Vector2(416f, 300f) / EyeManager.PixelsPerMeter);

    private readonly WGPsionicShrineViewSystem _system;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprite;
    private readonly ShaderInstance _unshaded;
    private readonly Texture _mirror;
    private readonly Texture _dark;
    private readonly Texture _light;
    private readonly Texture _core;
    private readonly Vector2[] _feet = new Vector2[4];
    private readonly float[] _stir = new float[4];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public WGPsionicShrineOverlay(WGPsionicShrineViewSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _transform = _entMan.System<SharedTransformSystem>();
        _sprite = _entMan.System<SpriteSystem>();
        _unshaded = _proto.Index(Unshaded).Instance();
        _mirror = _cache.GetResource<TextureResource>(Mirror).Texture;
        var lantern = _cache.GetResource<RSIResource>(Lantern).RSI;
        _dark = lantern["dark"].Frame0;
        _light = lantern["light"].Frame0;
        _core = lantern["core"].Frame0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        DrawAnomaly(args.WorldHandle, args.MapId, eye.Rotation);
        DrawAll(args.WorldHandle, args.MapId, args.WorldBounds, eye.Rotation, 1f);
    }

    /// <summary>The anomaly as it always looks, but before the water, so it goes on past the water's edge.</summary>
    private void DrawAnomaly(DrawingHandleWorld handle, MapId map, Angle eye)
    {
        if (_system.Anomaly is not { } anomaly || !_entMan.TryGetComponent(anomaly, out SpriteComponent? sprite)
            || !_entMan.TryGetComponent(anomaly, out TransformComponent? xform) || xform.MapID != map)
            return;

        var (at, facing) = _transform.GetWorldPositionRotation(xform);
        _sprite.RenderSprite((anomaly, sprite), handle, eye, facing, at);
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    /// <summary>Draws the water of every shrine in sight, whoever's picture it is for.</summary>
    public void DrawAll(DrawingHandleWorld handle, MapId map, in Box2Rotated bounds, Angle eye, float strength)
    {
        var own = _entMan.GetComponentOrNull<WGPsionComponent>(_player.LocalEntity)?.Colour ?? WGPsionics.FieldBlue;
        foreach (var (uid, view) in _system.Views)
        {
            if (view.Shown <= 0f || !_entMan.TryGetComponent(uid, out TransformComponent? xform) || xform.MapID != map)
                continue;

            var at = _transform.GetWorldPosition(xform);
            if (!bounds.CalcBoundingBox().Enlarged(8f).Contains(at))
                continue;

            DrawWater(handle, uid, view, at, eye, own, view.Shown * strength);
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawWater(DrawingHandleWorld handle, EntityUid shrine, WGShrineView view, Vector2 at, Angle eye, Color own, float strength)
    {
        _system.Standing(shrine, eye, _feet, _stir);
        var water = view.Water;
        water.SetParameter("mirror", _mirror);
        water.SetParameter("tilt", (float) view.Tilt);
        water.SetParameter("time", _system.Clock);
        water.SetParameter("rough", view.Rough);
        water.SetParameter("strength", strength);
        water.SetParameter("own", new Vector3(own.R, own.G, own.B));
        water.SetParameter("lit", view.Lit);
        water.SetParameter("feet", _feet);
        water.SetParameter("stir", _stir);
        water.SetParameter("shade", view.Shade);
        water.SetParameter("under", _system.Under(shrine, eye));

        // It lies across the screen whichever way the camera is turned, as the shrine does.
        handle.SetTransform(Matrix3x2.CreateRotation((float) -eye.Theta) * Matrix3x2.CreateTranslation(at));
        handle.UseShader(water);
        handle.DrawTextureRect(Texture.White, Sea);

        handle.UseShader(_unshaded);
        var fade = Color.White.WithAlpha(strength * strength);
        var ink = WGMindBrush.Ink(own);
        for (var i = 0; i < view.Lit.Length; i++)
        {
            var seat = WGPsionicShrineViewSystem.Seat(i) * EyeManager.PixelsPerMeter;
            var corner = new Vector2(MathF.Round(seat.X) - 5f, MathF.Round(seat.Y) - 2f + _system.Bob(i, view)) / EyeManager.PixelsPerMeter;
            var box = Box2.FromDimensions(corner, (Vector2) _dark.Size / EyeManager.PixelsPerMeter);
            var lit = Math.Clamp(view.Lit[i], 0f, 1f);
            handle.DrawTextureRect(_dark, box, fade);
            handle.DrawTextureRect(_light, box, ink.WithAlpha(fade.A * lit));
            handle.DrawTextureRect(_core, box, Color.White.WithAlpha(fade.A * lit));
        }
    }
}
