using System.IO;
using System.Linq;
using Content.Server._WG.Performance;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Checks a grid parsed off the main thread loads the same as one loaded straight from its file.</summary>
[TestFixture]
[TestOf(typeof(WGGridFileReader))]
public sealed class WGGridFileReaderTest
{
    private static readonly ResPath Hull = new("/SharedMaps/_WG/Shipyard/Shuttles/Mieyo/dredger.yml");

    [Test]
    public async Task ParsedLoadMatchesTryLoadGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var direct = await pair.CreateTestMap();
        var parsed = await pair.CreateTestMap();

        var data = await WGGridFileReader.ReadAsync(resources, Hull);
        Assert.That(data, Is.Not.Null, "The hull file should read as one document.");

        await server.WaitAssertion(() =>
        {
            Assert.That(loader.TryLoadGrid(direct.MapId, Hull, out var straight), Is.True);
            Assert.That(WGGridFileReader.TryLoad(loader, data!, Hull, parsed.MapId, out var fromData), Is.True);

            Assert.That(Count(fromData!.Value.Owner), Is.EqualTo(Count(straight!.Value.Owner)),
                "Both loads should put the same number of entities on the hull.");
            Assert.That(entMan.GetComponent<MapGridComponent>(fromData.Value.Owner).LocalAABB,
                Is.EqualTo(entMan.GetComponent<MapGridComponent>(straight.Value.Owner).LocalAABB));

            entMan.DeleteEntity(straight.Value.Owner);
            entMan.DeleteEntity(fromData.Value.Owner);
        });

        await pair.CleanReturnAsync();

        int Count(EntityUid grid)
        {
            var count = 0;
            var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
            while (children.MoveNext(out _))
            {
                count++;
            }

            return count;
        }
    }

    /// <summary>The file of a whole map can be read as that of the one grid on it. A map with more on it is refused.</summary>
    [Test]
    public async Task AWholeMapReadsAsItsGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var maps = server.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var one = new ResPath("/wg_whole_map_one_grid.yml");
        var two = new ResPath("/wg_whole_map_two_grids.yml");
        var target = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var mapId, runMapInit: false);
            Grid(mapId);
            Assert.That(loader.TrySaveMap(mapId, one), Is.True);
            Grid(mapId);
            Assert.That(loader.TrySaveMap(mapId, two), Is.True);
            entMan.DeleteEntity(map);
        });

        var data = await WGGridFileReader.ReadAsync(resources, one, takeGrid: true);
        await server.WaitAssertion(() =>
        {
            Assert.That(WGGridFileReader.TryLoad(loader, data!, one, target.MapId, out var grid), Is.True, "It doesn't load as a grid.");
            var xform = entMan.GetComponent<TransformComponent>(grid!.Value.Owner);
            Assert.That(xform.MapUid, Is.EqualTo(target.MapUid));
            Assert.That(xform.ChildCount, Is.EqualTo(1), "What stood on the grid isn't on it.");
        });

        Assert.ThrowsAsync<InvalidDataException>(() => WGGridFileReader.ReadAsync(resources, two, takeGrid: true));
        await pair.CleanReturnAsync();
        return;

        void Grid(MapId map)
        {
            var grid = maps.CreateGridEntity(map);
            maps.SetTile(grid, Vector2i.Zero, new Tile(1));
            entMan.SpawnAttachedTo("WallSolid", maps.GridTileToLocal(grid, grid, Vector2i.Zero));
        }
    }

    [Test]
    public async Task MissingFileReadsAsNull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var resources = pair.Server.ResolveDependency<IResourceManager>();

        Assert.That(await WGGridFileReader.ReadAsync(resources, new ResPath("/SharedMaps/_WG/none.yml")), Is.Null);

        await pair.CleanReturnAsync();
    }
}
