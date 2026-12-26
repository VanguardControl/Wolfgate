#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.Server._WG.Planets;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._WG.CCVar;
using Content.Shared.Chemistry.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>What wild animals and spills leave behind on a planet goes once nobody has been near, and nothing else does.</summary>
[TestFixture]
public sealed class PlanetLitterTest
{
    /// <summary>A wild animal's corpse goes after its time; one somebody moved or put something on stays.</summary>
    [Test]
    public async Task OnlyUntouchedWildCorpsesGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ground = layers[0];
        var ecology = server.System<WGPlanetFaunaSystem>();
        var nobody = new List<EntityCoordinates>();
        EntityUid wild = default, moved = default, laden = default;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var grid = em.GetComponent<MapGridComponent>(ground);
            var tile = server.ResolveDependency<ITileDefinitionManager>()["FloorFlesh"].TileId;
            foreach (var x in new[] { 0, 8, 16, 24, 32, 40, 48 })
            {
                maps.SetTile(ground, grid, new Vector2i(x, 0), new Tile(tile));
                em.SpawnAttachedTo("WGFaunaAsclepiu", new EntityCoordinates(ground, new Vector2(x, 0)));
            }

            var viewer = new[] { new EntityCoordinates(ground, new Vector2(20, 40)) };
            for (var i = 0; i < 4; i++)
                ecology.RefreshPopulation(viewer);

            var animals = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<WGPlanetWildlifeComponent>();
            while (query.MoveNext(out var uid, out var wildlife))
            {
                if (wildlife.Ground == ground)
                    animals.Add(uid);
            }

            Assert.That(animals, Has.Count.GreaterThanOrEqualTo(3), "Precondition: too few animals came.");
            (wild, moved, laden) = (animals[0], animals[1], animals[2]);
        });

        // An item that turns up later is not one the animal was born with.
        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
        {
            foreach (var uid in new[] { wild, moved, laden })
                server.System<MobStateSystem>().ChangeMobState(uid, MobState.Dead);

            em.GetComponent<WGPlanetWildlifeComponent>(moved).Taken = true;
            em.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(laden, Vector2.Zero));

            // Noted as dead, then long ago.
            ecology.RefreshPopulation(nobody);
            var longAgo = server.ResolveDependency<IGameTiming>().CurTime - TimeSpan.FromSeconds(PlanetCVars.CorpseRetire.DefaultValue + 1);
            foreach (var uid in new[] { wild, moved, laden })
                em.GetComponent<WGPlanetWildlifeComponent>(uid).LastNearby = longAgo;

            ecology.RefreshPopulation(nobody);
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(wild), Is.True, "A wild corpse nobody came back for stayed.");
                Assert.That(em.Deleted(moved), Is.False, "A corpse somebody moved was deleted.");
                Assert.That(em.Deleted(laden), Is.False, "A corpse with somebody's item on it was deleted.");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>A spill on bare ground goes after its time; one on a floor somebody built stays.</summary>
    [Test]
    public async Task OnlyPuddlesOnBareGroundGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ground = layers[0];
        var puddles = server.System<WGPlanetPuddleSystem>();
        var bare = new Vector2i(200, 40);
        var floor = new Vector2i(240, 40);
        EntityUid wild = default, indoors = default;

        await CavernFixture.LoadChunks(pair, ground, bare, bare + new Vector2i(23, 23));
        await CavernFixture.LoadChunks(pair, ground, floor, floor);
        await LayTiles(pair, ground, floor - new Vector2i(2, 2), floor + new Vector2i(2, 2));
        await server.WaitRunTicks(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.PuddleRetire, 1f);
            var spills = server.System<PuddleSystem>();

            // Dry ground with nothing on it, whatever this world grows here.
            var maps = server.System<SharedMapSystem>();
            var grid = em.GetComponent<MapGridComponent>(ground);
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            Vector2i? dry = null;
            for (var x = 0; x < 24 && dry == null; x++)
            for (var y = 0; y < 24 && dry == null; y++)
            {
                var index = bare + new Vector2i(x, y);
                if (maps.TryGetTileRef(ground, grid, index, out var tile)
                    && !tile.Tile.IsEmpty
                    && tiles[tile.Tile.TypeId] is ContentTileDefinition { WGLiquidDepth: <= 0, WGBedDepth: <= 0, WGBasinDepth: <= 0 }
                    && !maps.GetAnchoredEntities(ground, grid, index).Any())
                    dry = index;
            }

            Assert.That(dry, Is.Not.Null, "Precondition: no dry, empty ground here.");
            bare = dry!.Value;
            // Blood, as TrySpillAt answers false for a reagent that spills through its own tile reaction, such as slime.
            Assert.That(spills.TrySpillAt(new EntityCoordinates(ground, CavernFixture.TileCentre(bare)), new Solution("Blood", 10), out wild, false), Is.True);
            Assert.That(spills.TrySpillAt(new EntityCoordinates(ground, CavernFixture.TileCentre(floor)), new Solution("Blood", 10), out indoors, false), Is.True);
            puddles.Sweep();
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
        await server.WaitPost(puddles.Sweep);
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(wild), Is.True, "A puddle on bare ground nobody is near stayed.");
                Assert.That(em.Deleted(indoors), Is.False, "A puddle on a built floor was deleted.");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
