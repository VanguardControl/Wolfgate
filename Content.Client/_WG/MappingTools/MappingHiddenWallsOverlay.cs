using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;

namespace Content.Client._WG.MappingTools;

/// <summary>A faint outline where Hide Walls took a wall away, in the wall's own shape.</summary>
public sealed partial class MappingHiddenWallsOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;

    private static readonly Color Outline = Color.FromHex("#9fc4e8").WithAlpha(0.35f);

    private readonly HashSet<EntityUid> _walls;
    private readonly TransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public MappingHiddenWallsOverlay(HashSet<EntityUid> walls)
    {
        IoCManager.InjectDependencies(this);
        _walls = walls;
        _transform = _entities.System<TransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var view = args.WorldAABB.Enlarged(1f);
        foreach (var uid in _walls)
        {
            if (!_entities.TryGetComponent(uid, out TransformComponent? xform) ||
                xform.MapID != args.MapId ||
                !_entities.TryGetComponent(uid, out FixturesComponent? fixtures))
            {
                continue;
            }

            var matrix = _transform.GetWorldMatrix(xform);
            if (!view.Contains(matrix.Translation))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard)
                    continue;

                handle.SetTransform(matrix);
                DrawShape(handle, fixture.Shape);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawShape(DrawingHandleWorld handle, IPhysShape shape)
    {
        switch (shape)
        {
            case PhysShapeAabb aabb:
                handle.DrawRect(aabb.LocalBounds, Outline, false);
                break;
            case PolygonShape polygon:
                for (var i = 0; i < polygon.VertexCount; i++)
                {
                    handle.DrawLine(polygon.Vertices[i], polygon.Vertices[(i + 1) % polygon.VertexCount], Outline);
                }

                break;
        }
    }
}
