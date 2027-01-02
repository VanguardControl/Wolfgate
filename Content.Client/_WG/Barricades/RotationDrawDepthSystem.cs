using Content.Shared._WG.Barricades;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Barricades;

/// <summary>
/// Draws south-facing barricades over mobs so they cover whoever stands behind them, folded ones under everybody, and
/// railings on the far edge of a tile under what stands on it.
/// </summary>
public sealed partial class RotationDrawDepthSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<RotationDrawDepthComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var rotation, out var sprite, out var xform))
        {
            var depth = rotation.DefaultDrawDepth;
            var facing = xform.LocalRotation.GetCardinalDir();
            if (_doorQuery.TryComp(uid, out var door) && door.State == DoorState.Open)
                depth = rotation.FoldedDrawDepth;
            else if (rotation.Behind.Contains(facing))
                depth = rotation.BehindDrawDepth;
            else if (facing == Direction.South)
                depth = rotation.SouthDrawDepth;

            if (sprite.DrawDepth != depth)
                _sprite.SetDrawDepth((uid, sprite), depth);
        }
    }
}
