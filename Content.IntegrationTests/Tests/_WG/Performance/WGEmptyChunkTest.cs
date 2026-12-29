#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.Worldgen.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems;
using Content.Server.Worldgen.Systems.Debris;
using Content.Shared._WG.Performance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>World chunks with nothing in them load, answer and unload the same as data as they do as entities.</summary>
[TestFixture]
[TestOf(typeof(WorldControllerSystem))]
public sealed class WGEmptyChunkTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: noiseChannel
  id: WGEmptyChunkTestDensity
  noiseType: Perlin
  outputMultiplier: 0
  minimum: 60

- type: entity
  id: WGEmptyChunkTestRock
  components:
  - type: LocalityLoader
    loadingDistance: 64

- type: spaceBiome
  id: WGEmptyChunkTestBarren
  priority: 0
  noiseRanges: {}
  chunkComponents:
  - type: DebrisFeaturePlacerController
    densityNoiseChannel: WGEmptyChunkTestDensity
    randomCancelChance: 1
  - type: SimpleDebrisSelector
    debrisTable:
    - id: WGEmptyChunkTestRock

- type: spaceBiome
  id: WGEmptyChunkTestRocky
  priority: 0
  noiseRanges: {}
  chunkComponents:
  - type: DebrisFeaturePlacerController
    densityNoiseChannel: WGEmptyChunkTestDensity
    randomCancelChance: 0
  - type: SimpleDebrisSelector
    debrisTable:
    - id: WGEmptyChunkTestRock

- type: entity
  id: WGEmptyChunkTestBarrenWorld
  components:
  - type: BiomeSelection
    biomes: [ WGEmptyChunkTestBarren ]

- type: entity
  id: WGEmptyChunkTestRockyWorld
  components:
  - type: BiomeSelection
    biomes: [ WGEmptyChunkTestRocky ]
";

    private static readonly Vector2 Here = new(64f, 64f);
    private static readonly Vector2 FarAway = new(200000f, 64f);

    /// <summary>
    /// The same chunks load whether empty ones are data or not; they stay through the grace, unload after it and load
    /// again when somebody is back.
    /// </summary>
    [Test]
    public async Task EmptyChunksLoadAndUnloadTheSame([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (map, loader) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);

        try
        {
            // 128 m is two chunks out, once the controller has added its margin: a disc of 13.
            await WaitFor(pair, () => Loaded() == 13, "The chunks round the loader didn't all load.");
            await server.WaitAssertion(() =>
            {
                var (entities, data) = world.WGCountLoaded(map);
                Assert.That(entities, Is.EqualTo(asData ? 0 : 13), "chunks held as entities");
                Assert.That(data, Is.EqualTo(asData ? 13 : 0), "chunks held as data");
                var controller = entMan.GetComponent<WorldControllerComponent>(map);
                Assert.That(controller.Chunks, Has.Count.EqualTo(asData ? 0 : 13));
                Assert.That(world.WGTryGetLoaders(map, Vector2i.Zero, controller, out var loaders), Is.True);
                Assert.That(loaders, Is.EquivalentTo(new[] { loader }), "The chunk doesn't say who loads it.");
                Assert.That(world.WGTryGetLoaders(map, new Vector2i(9, 9), controller, out _), Is.False, "A chunk nobody loads is loaded.");
                Assert.That(controller.Chunks, Has.Count.EqualTo(asData ? 0 : 13), "Asking for a chunk made one.");
                xforms.SetWorldPosition(loader, FarAway);
            });

            // The next sweep loads the chunks out there; those here are still in their grace.
            await WaitFor(pair, () => Loaded() == 26, "The chunks left behind unloaded without a grace.");
            await WaitFor(pair, () => Loaded() == 13, "The chunks left behind stayed loaded past their grace.");
            await server.WaitPost(() => xforms.SetWorldPosition(loader, Here));
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), "Coming back loaded nothing.");
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
        return;

        int Loaded()
        {
            var (entities, data) = world.WGCountLoaded(map);
            return entities + data;
        }
    }

    /// <summary>A chunk that lays out rocks is an entity either way, and owns them.</summary>
    [Test]
    public async Task ChunksWithRocksStayEntities([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var (map, _) = await MakeWorld(pair, "WGEmptyChunkTestRocky", asData);

        try
        {
            await WaitFor(pair, () => world.WGCountLoaded(map) is (13, 0), "The chunks with rocks didn't all load as entities.");
            await server.WaitAssertion(() =>
            {
                foreach (var chunk in entMan.GetComponent<WorldControllerComponent>(map).Chunks.Values)
                {
                    var rocks = entMan.GetComponent<DebrisFeaturePlacerControllerComponent>(chunk).OwnedDebris.Values;
                    Assert.That(rocks, Is.Not.Empty, "A chunk of the rocky biome laid out no rock.");
                    Assert.That(rocks.All(rock => entMan.EntityExists(rock)), Is.True);
                }
            });
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rock set down in an empty chunk belongs to it, as when a claimed rock is let go: the chunk is an entity again,
    /// still loaded, lays out nothing more, and unloads with the rock.
    /// </summary>
    [Test]
    public async Task ARockCanBeGivenToAnEmptyChunk([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var debris = server.System<DebrisFeaturePlacerSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (map, loader) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);
        EntityUid chunk = default, rock = default;

        try
        {
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), "The loader's own chunk didn't load.");
            await server.WaitAssertion(() =>
            {
                rock = entMan.SpawnAttachedTo(null, new EntityCoordinates(map, Here));
                debris.ReturnDebris(rock);
                Assert.That(debris.GetDebrisOwner(rock), Is.Not.Null, "The chunk didn't take the rock.");
                chunk = debris.GetDebrisOwner(rock)!.Value;
                Assert.That(entMan.GetComponent<WorldControllerComponent>(map).Chunks[Vector2i.Zero], Is.EqualTo(chunk));
                Assert.That(entMan.HasComponent<LoadedChunkComponent>(chunk), Is.True, "The chunk forgot that it is loaded.");
                Assert.That(entMan.GetComponent<LoadedChunkComponent>(chunk).Loaders, Is.EquivalentTo(new[] { loader }));
                Assert.That(entMan.GetComponent<DebrisFeaturePlacerControllerComponent>(chunk).OwnedDebris, Has.Count.EqualTo(1));
                xforms.SetWorldPosition(loader, FarAway);
            });

            await WaitFor(pair, () => !entMan.HasComponent<LoadedChunkComponent>(chunk), "The chunk never unloaded.");
            await WaitFor(pair, () => !entMan.EntityExists(rock), "The rock outlived the chunk it was given to.");
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>What waits for somebody to come near is told so in an empty chunk, and makes no chunks round itself.</summary>
    [Test]
    public async Task WhatWaitsForAVisitorIsTold([Values] bool asData)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var world = server.System<WorldControllerSystem>();
        var (map, _) = await MakeWorld(pair, "WGEmptyChunkTestBarren", asData);
        EntityUid near = default, far = default;

        try
        {
            await WaitFor(pair, () => IsLoaded(entMan, world, map, Vector2i.Zero), "The loader's own chunk didn't load.");
            await server.WaitPost(() =>
            {
                near = entMan.SpawnAttachedTo("WGEmptyChunkTestRock", new EntityCoordinates(map, Here + new Vector2(20f, 0f)));
                far = entMan.SpawnAttachedTo("WGEmptyChunkTestRock", new EntityCoordinates(map, new Vector2(-50000f, 0f)));
            });

            await WaitFor(pair, () => !entMan.HasComponent<LocalityLoaderComponent>(near), "The rock near the loader was never told.");
            await pair.RunSeconds(1f); // Each rock looks twice a second.
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.HasComponent<LocalityLoaderComponent>(far), Is.True, "A rock nobody is near was told somebody is.");
                Assert.That(entMan.GetComponent<WorldControllerComponent>(map).Chunks.Keys.Where(at => at.X < -100), Is.Empty,
                    "A rock nobody is near made the chunks round itself.");
            });
        }
        finally
        {
            await server.WaitPost(() => entMan.DeleteEntity(map));
        }

        await pair.CleanReturnAsync();
    }

    private static bool IsLoaded(IEntityManager entMan, WorldControllerSystem world, EntityUid map, Vector2i at)
    {
        return world.WGTryGetLoaders(map, at, entMan.GetComponent<WorldControllerComponent>(map), out _);
    }

    /// <summary>A world map of one biome with a loader on it. The pair puts the cvars back when it is returned.</summary>
    private static async Task<(EntityUid Map, EntityUid Loader)> MakeWorld(Pair.TestPair pair, string biome, bool asData)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid map = default, loader = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGEmptyChunkCVars.EmptyChunksAsData, asData);
            server.CfgMan.SetCVar(WGPerformanceCVars.ChunkUnloadGrace, 5f);
            map = server.System<SharedMapSystem>().CreateMap(out var mapId);
            var world = server.ProtoMan.Index<EntityPrototype>(biome + "World");
            entMan.AddComponents(map, world.Components);
            entMan.EnsureComponent<WorldControllerComponent>(map);
            loader = entMan.Spawn(null, new MapCoordinates(Here, mapId));
            entMan.EnsureComponent<WorldLoaderComponent>(loader);
        });
        return (map, loader);
    }

    /// <summary>Runs until something is so, for up to 20 seconds; the controller sweeps once a second.</summary>
    private static async Task WaitFor(Pair.TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 600 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, Is.True, message);
    }
}
