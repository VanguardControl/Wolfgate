using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Breach;

/// <summary>
/// The overdraw flash, 0.46 seconds. The view breaks from the Esper outwards, they are facing the wrong way in their own
/// piece, the view is thrown and the middle is empty, and for a moment they stand in the palm of a hand. The camera
/// itself never moves. With reduced motion only the broken view shows, and nothing is thrown.
/// </summary>
public sealed partial class WGPsionicBreachOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _cache = default!;

    /// <summary>What the Esper's own piece shows during a step.</summary>
    private enum Own : byte
    {
        AsIs,
        Turned,
        Gone,
    }

    /// <summary>One step of the break: its picture, how long it lasts and how the pieces have moved, in glass pixels.</summary>
    private readonly record struct Step(int Glass, float Seconds, bool Broken, float Spread, Vector2 Slide, float Light, Own Own);

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicBreach";
    private const string Path = "/Textures/_WG/Psionics/Breach/";
    private const int Panes = 7;
    private const float LongestFrame = 0.05f;

    /// <summary>Where the palm is from the middle of the view, in tiles, up and right.</summary>
    private static readonly Vector2 Palm = new(-134f / 32f, -94f / 32f);

    private static readonly Color Eyes = Color.FromHex("#F59BEA");

    private static readonly Step[] Full =
    {
        new(0, 0.04f, false, 0f, default, 1f, Own.AsIs),
        new(1, 0.05f, true, 0.4f, default, 0.8f, Own.AsIs),
        new(2, 0.11f, true, 1f, default, 0.62f, Own.Turned),
        new(3, 0.04f, true, 1.6f, new Vector2(-33f, -23f), 0.6f, Own.AsIs),
        new(4, 0.14f, true, 2.2f, new Vector2(-67f, -47f), 0.55f, Own.Gone),
        new(5, 0.04f, false, 0f, new Vector2(6f, 4f), 1f, Own.AsIs),
        new(6, 0.04f, false, 0f, new Vector2(-3f, -2f), 1f, Own.AsIs),
    };

    private static readonly Step[] Calm =
    {
        new(2, 0.2f, true, 1f, default, 0.62f, Own.Turned),
    };

    private readonly ShaderInstance _shader;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly Texture[] _panes = new Texture[Panes];
    private Texture? _cells;
    private Step[] _steps = Full;
    private float? _at;
    private float _slow = 1f;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public WGPsionicBreachOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(Shader).InstanceUnique();
        _sprite = _entMan.System<SpriteSystem>();
        _transform = _entMan.System<SharedTransformSystem>();
        ZIndex = 200;
    }

    /// <summary>Plays the flash. A <paramref name="slow"/> of ten makes each step last ten times as long.</summary>
    public void Start(bool calm, float slow = 1f)
    {
        _steps = calm ? Calm : Full;
        _slow = slow;
        _at = 0f;
    }

    /// <summary>A long frame only moves the flash on by a short one, so a hitch can't swallow a step.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        if (_at is { } at)
            _at = at + Math.Min(args.DeltaSeconds, LongestFrame) / _slow;
    }

    /// <summary>The step showing now, if the flash is still playing.</summary>
    private Step? Now()
    {
        if (_at is not { } at)
            return null;

        foreach (var step in _steps)
        {
            if (at < step.Seconds)
                return step;

            at -= step.Seconds;
        }

        _at = null;
        return null;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _at != null
               && _entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
               && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || _player.LocalEntity is not { } player || Now() is not { } step)
            return;

        if (_cells == null)
        {
            _cells = _cache.GetResource<TextureResource>(Path + "cells.png").Texture;
            for (var i = 0; i < Panes; i++)
            {
                _panes[i] = _cache.GetResource<TextureResource>($"{Path}glass-{i}.png").Texture;
            }
        }

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("cells", _cells);
        _shader.SetParameter("glass", _panes[step.Glass]);
        _shader.SetParameter("view", (Vector2) args.Viewport.Size);
        _shader.SetParameter("pixel", Math.Max(1f, MathF.Round(args.Viewport.RenderScale.X)));
        _shader.SetParameter("spread", step.Spread);
        _shader.SetParameter("slide", step.Slide);
        _shader.SetParameter("light", step.Light);
        _shader.SetParameter("broken", step.Broken);
        _shader.SetParameter("hollow", step.Own == Own.Gone);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);

        if (step.Own == Own.AsIs || !_entMan.TryGetComponent(player, out SpriteComponent? sprite) || args.Viewport.Eye is not { } eye)
            return;

        var facing = _transform.GetWorldRotation(player);
        var at = _transform.GetWorldPosition(player);
        if (step.Own == Own.Gone)
        {
            _sprite.RenderSprite((player, sprite), handle, eye.Rotation, facing, at + (-eye.Rotation).RotateVec(Palm));
            return;
        }

        var turned = (facing + eye.Rotation).GetCardinalDir().GetOpposite();
        _sprite.RenderSprite((player, sprite), handle, eye.Rotation, facing, at, turned);
        if (turned != Direction.South)
            return;

        foreach (var x in new[] { -1.5f, 1.5f })
        {
            var spot = at + (-eye.Rotation).RotateVec(new Vector2(x, 7.5f) / 32f);
            handle.DrawRect(new Box2Rotated(Box2.CenteredAround(spot, Vector2.One / 32f), -eye.Rotation, spot), Eyes);
        }
    }
}
