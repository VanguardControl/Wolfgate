using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.Land;

/// <summary>Rolls a loose shelf aside as it opens: along the wall it is in, over whatever is beside it.</summary>
public sealed partial class WGLooseShelfSystem : EntitySystem
{
    /// <summary>Tiles it rolls, and seconds that takes.</summary>
    private const float Rolls = 0.86f, Takes = 0.7f;

    [Dependency] private SpriteSystem _sprites = default!;

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var shelves = EntityQueryEnumerator<WGLooseShelfComponent, DoorComponent, SpriteComponent>();
        while (shelves.MoveNext(out var uid, out var shelf, out var door, out var sprite))
        {
            var to = door.State is DoorState.Open or DoorState.Opening ? 1f : 0f;
            if (shelf.Aside.Equals(to))
                continue;

            shelf.Aside = Math.Clamp(shelf.Aside + Math.Sign(to - shelf.Aside) * frameTime / Takes, 0f, 1f);
            // It never turns, so the way it rolls is told from the walls it has joined.
            _sprites.SetOffset((uid, sprite), (JoinsAcross((uid, sprite)) ? Vector2.UnitX : Vector2.UnitY) * Rolls * shelf.Aside);
        }
    }

    /// <summary>True if there is wall to the east or west of it: the smoothed state's number has 4 or 8 in it.</summary>
    private bool JoinsAcross(Entity<SpriteComponent> shelf)
    {
        var state = _sprites.LayerGetRsiState(shelf.AsNullable(), 0).Name;
        return state == null || !int.TryParse(state.AsSpan(state.LastIndexOf('-') + 1), out var joins) || (joins & 12) != 0;
    }
}
