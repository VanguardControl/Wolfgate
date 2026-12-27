using Content.Shared._WG.Proteans;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Proteans;

public sealed partial class WGNanomassSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>Tiles tried for each blob before it falls at the Protean's feet.</summary>
    private const int SplatterTries = 8;

    /// <summary>Throws mass off a Protean as slurry, in one to three blobs on clear tiles a few steps from it.</summary>
    public void Splatter(Entity<WGNanomassComponent> ent, float mass)
    {
        var blobs = _random.Next(1, ent.Comp.SplatterBlobs + 1);
        for (var i = 0; i < blobs; i++)
        {
            SpillSlurry(SplatterSpot(ent), ent.Comp.SlurryPrototype, mass / blobs);
        }
    }

    /// <summary>A clear tile it could be flung to, a random one of those near; over open space, any spot that near.</summary>
    private EntityCoordinates SplatterSpot(Entity<WGNanomassComponent> ent)
    {
        var feet = _transform.GetMoverCoordinates(ent);
        var reach = ent.Comp.SplatterRange;
        if (Transform(ent).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return feet.Offset(_random.NextAngle().ToVec() * _random.NextFloat(1f, reach));

        var here = _maps.TileIndicesFor(grid, gridComp, Transform(ent).Coordinates);
        var near = new List<Vector2i>();
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        {
            if (x * x + y * y is var squared && squared > 0 && squared <= reach * reach)
                near.Add(new Vector2i(x, y));
        }

        for (var i = 0; i < SplatterTries && near.Count > 0; i++)
        {
            var step = _random.PickAndTake(near);
            var tile = here + step;
            if (!_maps.TryGetTileRef(grid, gridComp, tile, out var turf) || turf.Tile.IsEmpty
                || _turf.IsTileBlocked(turf, CollisionGroup.Impassable))
                continue;

            var spot = _maps.GridTileToLocal(grid, gridComp, tile);
            if (_interaction.InRangeUnobstructed(ent.Owner, spot, reach + 1f, CollisionGroup.Impassable))
                return spot;
        }

        return feet;
    }
}
