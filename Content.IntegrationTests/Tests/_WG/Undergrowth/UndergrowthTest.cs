#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._WG.Undergrowth;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._DV.Planet;
using Content.Server.Parallax;
using Content.Shared._WG.Undergrowth;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Undergrowth;

/// <summary>A biome's weeds are grown by the client, where its noise has them, and the server makes none.</summary>
[TestFixture]
[TestOf(typeof(WGUndergrowthVisualsSystem))]
public sealed class UndergrowthTest
{
    private const string Level = "WGCathedralSurface", Grass = "WGFloorCathedralGrass";
    private const int Half = 8;

    [Test]
    public async Task TheClientGrowsThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = (pair.Server, pair.Client);
        var em = server.EntMan;
        var maps = em.System<SharedMapSystem>();
        var biomes = em.System<BiomeSystem>();
        var undergrowth = em.System<WGUndergrowthSystem>();
        await PlanetFixture.EnableFeature(pair);

        // A meadow about somebody.
        var map = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            map = em.System<PlanetSystem>().SpawnPlanet(Level);
            var grass = new Tile(server.ResolveDependency<ITileDefinitionManager>()[Grass].TileId);
            maps.SetTiles(map, em.GetComponent<MapGridComponent>(map), Meadow().Select(tile => (tile, grass)).ToList());
        });
        await PlanetFixture.AttachViewer(pair, map, new Vector2(0.5f, 0.5f));
        for (var attempt = 0; attempt < 120 && !biomes.WgIsChunkLoaded((map, em.GetComponent<BiomeComponent>(map)), Vector2i.Zero); attempt++)
            await pair.RunTicksSync(1);

        await pair.RunTicksSync(10);
        var expected = new List<string>();
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityQuery<WGUndergrowthComponent>(true), Is.Empty, "The server makes them as well.");
            var grid = em.GetComponent<MapGridComponent>(map);
            foreach (var tile in Meadow())
            {
                if (biomes.TryGetEntity(tile, em.GetComponent<BiomeComponent>(map), (map, grid), out var proto) && undergrowth.IsUndergrowth(proto)
                    && !maps.GetAnchoredEntities(map, grid, tile).MoveNext(out _))
                    expected.Add($"{proto} {tile}");
            }

            Assert.That(expected, Is.Not.Empty, "There is nothing in the meadow.");
        });

        var there = pair.ToClientUid(map);
        await client.WaitAssertion(() =>
        {
            var visuals = client.EntMan.System<WGUndergrowthVisualsSystem>();
            var view = new Box2(-Half, -Half, Half, Half);
            for (var look = 0; look < 60; look++)
            {
                visuals.Look(there, view);
            }

            Assert.That(Grown(), Is.EquivalentTo(expected));

            // A floor laid over it takes away what grew there.
            var gone = client.EntMan.EntityQuery<WGUndergrowthComponent, TransformComponent>().Select(one => one.Item2.LocalPosition.Floored()).First(tile => Meadow().Contains(tile));
            var plating = new Tile(client.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            client.EntMan.System<SharedMapSystem>().SetTile(there, client.EntMan.GetComponent<MapGridComponent>(there), gone, plating);
            visuals.Look(there, view);
            Assert.That(Grown().Any(one => one.EndsWith($" {gone}")), Is.False, "It grows through the floor.");
        });

        await server.WaitPost(() => em.DeleteEntity(map));
        await pair.CleanReturnAsync();

        List<string> Grown()
        {
            return client.EntMan.EntityQuery<WGUndergrowthComponent, TransformComponent, MetaDataComponent>()
                .Where(one => Meadow().Contains(one.Item2.LocalPosition.Floored()))
                .Select(one => $"{one.Item3.EntityPrototype!.ID} {one.Item2.LocalPosition.Floored()}").ToList();
        }
    }

    private static List<Vector2i> Meadow()
    {
        return Enumerable.Range(0, Half * Half * 4).Select(i => new Vector2i(i % (Half * 2) - Half, i / (Half * 2) - Half)).ToList();
    }
}
