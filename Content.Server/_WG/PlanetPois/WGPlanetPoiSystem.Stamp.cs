using System.Linq;
using System.Threading.Tasks;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.PlanetPois;

/// <summary>Map files laid down where another system says, merged into the ground as a table's sites are.</summary>
public sealed partial class WGPlanetPoiSystem
{
    /// <summary>
    /// Merges a map file into a level's ground or a grid over it, with its tile 0, 0 on <paramref name="origin"/>. Returns the tiles laid, or none.
    /// Refuses a map that leaves <paramref name="box"/> or has things on missing tiles. The biome isn't told.
    /// </summary>
    public async Task<HashSet<Vector2i>> StampAsync(Entity<MapGridComponent> level, ResPath path, Box2i box, Vector2i origin, int turns, HashSet<EntityUid> created)
    {
        if (await LoadCityLevelAsync(0, path, null) is not { } load)
            throw new InvalidOperationException($"{path} is not a map of one grid.");

        try
        {
            if (TerminatingOrDeleted(level))
                return new HashSet<Vector2i>();

            var drawn = LevelTiles(load.Grid);
            foreach (var tile in drawn)
            {
                if (!Contains(box, tile))
                    throw new InvalidOperationException($"{path} has a tile at {tile}, outside its box.");
            }

            // The merge checks what is on the grid. These were set aside, and it never sees them.
            foreach (var thing in load.Deferred)
            {
                if (!drawn.Contains(thing.Position.Floored()))
                    throw new InvalidOperationException($"{thing.Proto} in {path} stands on nothing at {thing.Position}.");
            }

            // A merge turns about the corner of tile 0, 0.
            var corner = origin - TurnTile(Vector2i.Zero, turns);
            var tiles = drawn.Select(tile => TurnTile(tile, turns) + corner).ToHashSet();
            var roofs = LevelRoofs(load.Grid).Select(tile => TurnTile(tile, turns) + corner).ToHashSet();
            await MergeSiteAsync(level, level.Comp, load.Grid, corner, box, created, new List<uint>(), turns);
            await SpawnStampedAsync(load.Deferred, level, corner, turns, created);
            if (TerminatingOrDeleted(level))
                return new HashSet<Vector2i>();

            EnsureComp<RoofComponent>(level);
            await SetRoofsAsync((level, level.Comp, null), tiles, roofs);
            return tiles;
        }
        finally
        {
            if (!TerminatingOrDeleted(load.Staging))
                QueueDel(load.Staging);
        }
    }

    /// <summary>Spawns the plain things a map's loading set aside, turned with their map, within the generation budget.</summary>
    private async Task SpawnStampedAsync(List<DeferredSpawn> deferred, EntityUid level, Vector2i corner, int turns, HashSet<EntityUid> created)
    {
        // Whether a prototype's sprite stays square to the grid is read out of its YAML.
        var aligned = new Dictionary<string, bool>();
        foreach (var (proto, position, rotation) in deferred)
        {
            await _preload.Breathe();
            if (TerminatingOrDeleted(level))
                return;

            var still = false;
            if (turns != 0 && !aligned.TryGetValue(proto, out still))
                aligned[proto] = still = GridAligned(proto);

            var at = new EntityCoordinates(level, Turns(turns).RotateVec(position) + corner);
            created.Add(SpawnAttachedTo(proto, at, rotation: still ? Angle.Zero : rotation + Turns(turns)));
        }
    }
}
