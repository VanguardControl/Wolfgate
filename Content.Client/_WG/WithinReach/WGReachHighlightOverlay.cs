using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._WG.WithinReach;

/// <summary>Shows in the room what a row of the window is: draws it on top of the pile, with a line around it.</summary>
public sealed class WGReachHighlightOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SpriteSystem _sprites;
    private readonly SharedTransformSystem _transforms;

    /// <summary>The most things drawn for one row.</summary>
    private const int MaxDrawn = 30;

    public readonly List<EntityUid> Targets = new();
    public Color Color = Color.White;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public WGReachHighlightOverlay(IEntityManager entities)
    {
        _entities = entities;
        _sprites = entities.System<SpriteSystem>();
        _transforms = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var eye = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        for (var i = 0; i < Targets.Count && i < MaxDrawn; i++)
        {
            var uid = Targets[i];
            if (!_entities.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.Visible ||
                !_entities.TryGetComponent(uid, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            var (position, rotation) = _transforms.GetWorldPositionRotation(xform);
            _sprites.RenderSprite((uid, sprite), handle, eye, rotation, position);
            handle.SetTransform(Matrix3x2.Identity);
            handle.DrawRect(_sprites.CalculateBounds((uid, sprite), position, rotation, eye), Color, false);
        }
    }
}
