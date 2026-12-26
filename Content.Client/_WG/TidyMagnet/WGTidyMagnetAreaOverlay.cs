using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._WG.TidyMagnet;

/// <summary>Outlines the area set in an open tidy magnet window, and the tile its target stands on.</summary>
public sealed class WGTidyMagnetAreaOverlay : Overlay
{
    private static readonly Color Area = Color.FromHex("#5ec8ff");
    private static readonly Color Target = Color.FromHex("#e8a33a");

    private readonly IEntityManager _entities;
    private readonly EntityUid _magnet;
    private readonly SharedTransformSystem _transform;
    private readonly WGTidyMagnetWindow _window;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGTidyMagnetAreaOverlay(IEntityManager entities, EntityUid magnet, WGTidyMagnetWindow window)
    {
        _entities = entities;
        _magnet = magnet;
        _transform = entities.System<SharedTransformSystem>();
        _window = window;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_window.State is not { } state || !_entities.TryGetComponent(_magnet, out TransformComponent? xform) ||
            xform.MapID != args.MapId || xform.GridUid is not { } grid || xform.ParentUid != grid)
            return;

        var handle = args.WorldHandle;
        handle.SetTransform(_transform.GetWorldMatrix(grid));

        var settings = _window.Edited;
        var tile = TileOf(xform.LocalPosition);
        if (settings.Rectangle && !state.Hull)
        {
            var area = new Box2(tile - new Vector2(settings.West, settings.South),
                tile + new Vector2(settings.East + 1, settings.North + 1));
            handle.DrawRect(area, Area.WithAlpha(0.08f));
            handle.DrawRect(area, Area.WithAlpha(0.7f), false);
        }
        else
        {
            handle.DrawCircle(xform.LocalPosition, settings.Reach, Area.WithAlpha(0.08f));
            handle.DrawCircle(xform.LocalPosition, settings.Reach, Area.WithAlpha(0.7f), false);
        }

        if (state.TargetSpot is { } spot)
        {
            var corner = TileOf(spot);
            handle.DrawRect(new Box2(corner, corner + Vector2.One), Target.WithAlpha(0.8f), false);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>The lower left corner of the tile a place in the grid is on.</summary>
    private static Vector2 TileOf(Vector2 position)
    {
        return new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y));
    }
}
