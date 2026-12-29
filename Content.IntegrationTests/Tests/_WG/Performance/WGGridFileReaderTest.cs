using System.Linq;
using Content.Server._WG.Performance;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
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

    [Test]
    public async Task MissingFileReadsAsNull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var resources = pair.Server.ResolveDependency<IResourceManager>();

        Assert.That(await WGGridFileReader.ReadAsync(resources, new ResPath("/SharedMaps/_WG/none.yml")), Is.Null);

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A map file comes apart into its map and its one grid, each loading by itself; one with anything else on the map
    /// doesn't come apart.
    /// </summary>
    [Test]
    public async Task MapComesApartIntoMapAndGrid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loader = server.System<MapLoaderSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var path = new ResPath("/wg_split_map.yml");
        var littered = new ResPath("/wg_split_map_littered.yml");
        var aboard = 0;

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var id, runMapInit: false);
            entMan.System<MetaDataSystem>().SetEntityName(map, "Split sector");
            Assert.That(loader.TryLoadGrid(id, Hull, out var grid, offset: new System.Numerics.Vector2(30f, 20f)), Is.True);
            aboard = entMan.GetComponent<TransformComponent>(grid!.Value.Owner).ChildCount;
            Assert.That(loader.TrySaveMap(id, path), Is.True);
            entMan.SpawnEntity("Crowbar", new Robust.Shared.Map.MapCoordinates(500f, 500f, id));
            Assert.That(loader.TrySaveMap(id, littered), Is.True);
            entMan.DeleteEntity(map);
        });

        Assert.That(await WGGridFileReader.ReadMapAsync(resources, littered), Is.Null, "What lay on the map would be lost.");
        var files = await WGGridFileReader.ReadMapAsync(resources, path);
        Assert.That(files, Is.Not.Null, "A map with one grid didn't come apart.");
        var target = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var options = new MapLoadOptions { ExpectedCategory = FileCategory.Map };
            Assert.That(loader.TryLoadGeneric(files!.Value.Map, "map", out var sector, options), Is.True);
            Assert.That(sector!.Maps, Has.Count.EqualTo(1));
            Assert.That(sector.Grids, Is.Empty);
            var map = sector.Maps.Single().Owner;
            Assert.That(entMan.GetComponent<MetaDataComponent>(map).EntityName, Is.EqualTo("Split sector"));

            Assert.That(WGGridFileReader.TryLoad(loader, files.Value.Grid, path, target.MapId, out var grid), Is.True);
            var xform = entMan.GetComponent<TransformComponent>(grid!.Value.Owner);
            Assert.That(xform.ChildCount, Is.EqualTo(aboard));

            entMan.DeleteEntity(map);
            entMan.DeleteEntity(grid.Value.Owner);
        });

        await pair.CleanReturnAsync();
    }
}
