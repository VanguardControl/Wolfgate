using System.Numerics;
using Content.Shared.Fluids.Components;

namespace Content.Server.Fluids.EntitySystems;

/// <summary>Keeps which parts of which grids hold a puddle, so a dry drain with none about searches nothing.</summary>
public sealed partial class DrainSystem
{
    /// <summary>Side of a part, in metres.</summary>
    private const float WGPuddleCell = 8f;

    private readonly HashSet<(EntityUid Grid, Vector2i Cell)> _wgPuddleCells = new();
    private TimeSpan _wgNextPuddleMap;

    /// <summary>
    /// Whether a puddle may be within range of a drain on its grid, as of the last second. True for a drain that isn't
    /// on a grid, which then searches.
    /// </summary>
    private bool WGPuddleNear(EntityUid drain, float range)
    {
        var xform = Transform(drain);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid)
            return true;

        WGMapPuddles();

        // A metre more, as a puddle fills its tile.
        var reach = new Vector2(range + 1f);
        var min = WGPuddleCellOf(xform.LocalPosition - reach);
        var max = WGPuddleCellOf(xform.LocalPosition + reach);
        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (_wgPuddleCells.Contains((grid, new Vector2i(x, y))))
                return true;
        }

        return false;
    }

    private void WGMapPuddles()
    {
        if (_wgTiming.CurTime < _wgNextPuddleMap)
            return;

        _wgNextPuddleMap = _wgTiming.CurTime + TimeSpan.FromSeconds(1);
        _wgPuddleCells.Clear();
        var query = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                _wgPuddleCells.Add((grid, WGPuddleCellOf(xform.LocalPosition)));
        }
    }

    private static Vector2i WGPuddleCellOf(Vector2 position)
    {
        return new Vector2i((int) MathF.Floor(position.X / WGPuddleCell), (int) MathF.Floor(position.Y / WGPuddleCell));
    }
}
