#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>What the Thaven tests share: a deck to stand on with station air over it.</summary>
public static class ThavenTestKit
{
    public const string Thaven = "MobThaven";
    public const string Human = "MobHuman";
    public const string Rock = "DesertStone";

    /// <summary>A test map with a deck of eight tiles by five.</summary>
    public static async Task<TestMapData> Deck(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
                }
            }

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        return map;
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
    }
}
