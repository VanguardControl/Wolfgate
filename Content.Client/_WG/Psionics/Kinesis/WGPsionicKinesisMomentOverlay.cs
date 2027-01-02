using System.Numerics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Hands.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>Draws the Kinesis animations over the bodies they are on, upright to the viewer and lit by themselves.</summary>
public sealed class WGPsionicKinesisMomentOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    /// <summary>Each frame is three tiles across, with the body in the middle.</summary>
    private static readonly Box2 Frame = Box2.CenteredAround(Vector2.Zero, new Vector2(3f, 3f));

    /// <summary>How far out from the middle of a body its hand is.</summary>
    private const float HandOut = 0.28f;

    /// <summary>With reduced motion a held picture fades over the last part of its time.</summary>
    private const float FadeSeconds = 0.3f;

    private readonly IEntityManager _entities;
    private readonly SharedContainerSystem _containers;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _unshaded;
    private readonly WGPsionicKinesisMomentSystem _moments;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public WGPsionicKinesisMomentOverlay(IEntityManager entities, IPrototypeManager prototypes, WGPsionicKinesisMomentSystem moments)
    {
        _entities = entities;
        _containers = entities.System<SharedContainerSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _unshaded = prototypes.Index(Unshaded).Instance();
        _moments = moments;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _moments.Playing.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var eye = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var bounds = args.WorldAABB.Enlarged(2f);
        handle.UseShader(_unshaded);
        foreach (var (uid, playing) in _moments.Playing)
        {
            if (_moments.Still && playing.Clip.Still < 0
                || !_entities.TryGetComponent(uid, out TransformComponent? xform) || xform.MapID != args.MapId
                || _entities.TryGetComponent(uid, out SpriteComponent? sprite) && !sprite.Visible
                || _containers.IsEntityInContainer(uid))
                continue;

            var (at, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!bounds.Contains(at))
                continue;

            // Everything is worked out as the viewer sees it, then turned back into the world.
            var (offset, turn, mirror) = Place(playing, rotation + eye, playing.Way + eye);
            handle.SetTransform(Matrix3Helpers.CreateTransform(at + (-eye).RotateVec(offset), turn - eye, new Vector2(mirror ? -1f : 1f, 1f)));

            var fade = 1f;
            if (_moments.Still && !playing.Clip.Loops && playing.Clip.Next == null && playing.Clip.Linger <= 0f)
                fade = Math.Clamp((_moments.Length(playing.Clip) - playing.Time) / FadeSeconds, 0f, 1f);

            var (colour, core) = _moments.Frame(playing);
            handle.DrawTextureRect(colour, Frame, playing.Colour.WithAlpha(fade));
            handle.DrawTextureRect(core, Frame, Color.White.WithAlpha(fade));
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    /// <summary>
    /// Where a clip goes on the viewer's screen. Pull and Throw point along the way the body flies, turned over rather
    /// than upside down when that is to the left.
    /// </summary>
    public static (Vector2 Offset, Angle Turn, bool Mirror) Place(WGPsionicKinesisPlaying playing, Angle facing, Angle way)
    {
        var left = Math.Cos(way.Theta) < -0.001;
        switch (playing.Moment)
        {
            case WGPsionicKinesisMoment.Pull:
            case WGPsionicKinesisMoment.Throw:
                return (Vector2.Zero, left ? way + Math.PI : way, left);
            case WGPsionicKinesisMoment.Wrest:
                return (Hand(playing.Hand, facing), Angle.Zero, left);
            case WGPsionicKinesisMoment.Manifest:
            case WGPsionicKinesisMoment.Reshape:
                return (Hand(playing.Hand, facing), Angle.Zero, false);
            default:
                return (Vector2.Zero, Angle.Zero, false);
        }
    }

    /// <summary>The left hand is on the viewer's right when somebody faces them.</summary>
    private static Vector2 Hand(HandLocation hand, Angle facing)
    {
        var side = hand switch
        {
            HandLocation.Left => 1f,
            HandLocation.Right => -1f,
            _ => 0f,
        };
        side *= facing.GetCardinalDir() switch
        {
            Direction.South => 1f,
            Direction.North => -1f,
            _ => 0f,
        };
        return new Vector2(side * HandOut, -0.03f);
    }
}
