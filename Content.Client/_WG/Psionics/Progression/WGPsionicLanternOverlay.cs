using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>The lanterns that show an Esper the way to a shrine, with the rings and the light they leave on water. Walls don't hide them.</summary>
public sealed partial class WGPsionicLanternOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _cache = default!;

    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly ResPath Lantern = new("/Textures/_WG/Psionics/Structures/shrine_lantern.rsi");

    /// <summary>What the shader draws on, in tiles from the lantern, y up: 176 by 112 game pixels, as it has it.</summary>
    private static readonly Box2 Patch = Box2.CenteredAround(Vector2.Zero, new Vector2(176f, 112f) / EyeManager.PixelsPerMeter);

    /// <summary>How brightly one burns when nothing waits for the Esper, and how much of that falls on the water.</summary>
    private const float Low = 0.75f;
    private const float LowGlow = 0.45f;

    private readonly WGPsionicLanternSystem _system;
    private readonly WGPsionicLookSystem _look;
    private readonly WGPsionicShrineViewSystem _shrines;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _unshaded;
    private readonly Texture _dark;
    private readonly Texture _light;
    private readonly Texture _core;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGPsionicLanternOverlay(WGPsionicLanternSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _look = _entMan.System<WGPsionicLookSystem>();
        _shrines = _entMan.System<WGPsionicShrineViewSystem>();
        _transform = _entMan.System<SharedTransformSystem>();
        _unshaded = _proto.Index(Unshaded).Instance();
        var lantern = _cache.GetResource<RSIResource>(Lantern).RSI;
        _dark = lantern["dark"].Frame0;
        _light = lantern["light"].Frame0;
        _core = lantern["core"].Frame0;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Shown > 0f && !_look.Covered
            && _entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is { } eye)
            DrawAll(args.WorldHandle, eye.Rotation, 1f);
    }

    /// <summary>Draws every lantern that is lit, whoever's picture it is for.</summary>
    public void DrawAll(DrawingHandleWorld handle, Angle eye, float strength)
    {
        if (_system.Shown <= 0f || _player.LocalEntity is not { } local || !_entMan.TryGetComponent(local, out WGPsionComponent? psion))
            return;

        var stands = _transform.GetWorldPosition(local);
        var way = eye.RotateVec(_system.Way);
        var ink = WGMindBrush.Ink(psion.Colour);
        var time = _shrines.Clock;
        foreach (var lantern in _system.Lanterns)
        {
            var shown = lantern.Shown * _system.Shown * strength;
            if (shown <= 0f)
                continue;

            var flicker = 0.92f + 0.08f * MathF.Sin(time * 2.6f + lantern.Seed);
            var lit = (_system.Waiting ? 1f : Low) * flicker;
            var water = lantern.Water;
            water.SetParameter("time", time);
            water.SetParameter("strength", shown);
            water.SetParameter("own", new Vector3(psion.Colour.R, psion.Colour.G, psion.Colour.B));
            water.SetParameter("lit", (_system.Waiting ? 1f : LowGlow) * flicker);
            water.SetParameter("seed", lantern.Seed);
            water.SetParameter("way", new Vector2(way.X, -way.Y));

            // It lies across the screen whichever way the camera is turned, as a shrine's sea does.
            handle.SetTransform(Matrix3x2.CreateRotation((float) -eye.Theta) * Matrix3x2.CreateTranslation(stands + lantern.From));
            handle.UseShader(water);
            handle.DrawTextureRect(Texture.White, Patch);

            handle.UseShader(_unshaded);
            var fade = shown * shown;
            var bob = MathF.Round(1.3f * MathF.Sin(time * 1.7f + lantern.Seed));
            var box = Box2.FromDimensions(new Vector2(-5f, -2f + bob) / EyeManager.PixelsPerMeter, (Vector2) _dark.Size / EyeManager.PixelsPerMeter);
            handle.DrawTextureRect(_dark, box, Color.White.WithAlpha(fade));
            handle.DrawTextureRect(_light, box, ink.WithAlpha(fade * lit));
            handle.DrawTextureRect(_core, box, Color.White.WithAlpha(fade * lit));
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }
}
