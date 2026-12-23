using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>What the Harpy tests share: a floor, and bodies that stay awake on the airless map.</summary>
public static class HarpyTestKit
{
    /// <summary>A tile under the open sky.</summary>
    public const string OpenTile = "FloorPlanetGrass";

    /// <summary>A tile indoors.</summary>
    public const string IndoorTile = "FloorSteel";

    /// <summary>Lays a square floor, with its first tile where the test map's grid has its own.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, string tile, int size = 5)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles[tile].TileId);
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
            {
                maps.SetTile(grid, new Vector2i(x, y), floor);
            }
        }
    }

    /// <summary>Spawns something at the middle of a tile.</summary>
    public static EntityUid Place(IEntityManager entMan, EntityUid grid, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a body that doesn't run out of air. Godmode, unless it has to be hurt.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, EntityUid grid, string prototype, int x, int y, bool godmode = true)
    {
        var body = Place(entMan, grid, prototype, x, y);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        if (godmode)
            entMan.System<SharedGodmodeSystem>().EnableGodmode(body);

        return body;
    }
}