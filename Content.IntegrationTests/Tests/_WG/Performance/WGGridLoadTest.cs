#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Performance;
using Content.Server.Spawners.Components;
using Content.Server.Traitor.Uplink.SurplusBundle;
using Content.Shared._WG.CCVar;
using Content.Shared.Containers;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Storage.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A grid loaded over many ticks comes out as one loaded in a single call, and one given up leaves nothing.</summary>
[TestFixture]
[TestOf(typeof(WGGridLoadSystem))]
public sealed class WGGridLoadTest
{
    private const string Button = "SignalButtonExt1";
    private const string Shutter = "BlastDoorExterior1Open";
    private const string PlainShip = "/SharedMaps/_WG/Shipyard/Shuttles/Mieyo/dredger.yml";
    private const string SpawnerShip = "/SharedMaps/_WG/Shipyard/Shuttles/Reaver/minerva.yml";
    private static readonly ResPath Hull = new(PlainShip);

    [Test]
    public async Task LoadsOverTicksAndLandsWhole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();
        var map = await pair.CreateTestMap();

        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.5f);
            load = loads.Begin(Hull);
        });

        await Finish(pair, load);
        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Done));
            Assert.That(load.Ticks, Is.GreaterThan(5), "The load was not spread over ticks.");
            var grid = load.Grid!.Value;
            var holding = entMan.GetComponent<TransformComponent>(grid).MapUid!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(grid).EntityPaused, Is.True, "It should wait on a paused map.");

            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            Assert.That(entMan.Deleted(holding), Is.True, "The map it was built on was left behind.");
            Assert.That(entMan.GetComponent<TransformComponent>(grid).MapUid, Is.EqualTo(map.MapUid));

            foreach (var uid in Aboard(entMan, grid))
            {
                var meta = entMan.GetComponent<MetaDataComponent>(uid);
                Assert.That(meta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized), entMan.ToPrettyString(uid).ToString());
                Assert.That(meta.EntityPaused, Is.False, entMan.ToPrettyString(uid).ToString());
            }

            entMan.DeleteEntity(grid);
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship loaded over many ticks is the ship a one-call load makes: the same things, in the same places and
    /// containers, anchored alike, on the same tiles.
    /// </summary>
    [Test]
    public async Task ComesOutAsAOneCallLoad([Values(PlainShip, SpawnerShip)] string file)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await Compare(pair, new ResPath(file));
        await pair.CleanReturnAsync();
    }

    /// <summary>The same for a ship saved out of a round, as the used lot keeps it.</summary>
    [Test]
    public async Task ASavedShipComesOutAsAOneCallLoad()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var path = new ResPath("/wg_grid_load_saved_ship.yml");

        EntityUid ship = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, Hull, out var loaded, offset: new Vector2(500f, 0f)), Is.True);
            ship = loaded!.Value.Owner;
        });

        // Lived in for a while, and with something of its owner's lying about.
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            var door = Aboard(entMan, ship).First(uid => entMan.HasComponent<DoorComponent>(uid));
            entMan.SpawnAttachedTo("Crowbar", entMan.GetComponent<TransformComponent>(door).Coordinates);
            Assert.That(server.System<ShipyardSystem>().TrySaveShip(ship, out var data), Is.True, "The ship should save.");
            using (var writer = server.ResolveDependency<IResourceManager>().UserData.OpenWriteText(path))
            {
                writer.Write(data);
            }

            entMan.DeleteEntity(ship);
        });

        await Compare(pair, path);
        await pair.CleanReturnAsync();
    }

    /// <summary>Loads a ship twice in one call and once over many ticks, and compares them as they arrive.</summary>
    /// <remarks>
    /// What a spawner or a locker's fill rolls differs from load to load. What stands where a spawner stood is held only to
    /// what that spawner can make; everything else has to match exactly.
    /// </remarks>
    private static async Task Compare(TestPair pair, ResPath file)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loads = server.System<WGGridLoadSystem>();
        var loader = server.System<MapLoaderSystem>();
        var map = await pair.CreateTestMap();

        // As mapped, with nothing map-initialised: where the spawners are, and what stands there besides.
        var spawners = new List<(Vector2i Tile, HashSet<string> Makes)>();
        var mapped = new HashSet<string> { string.Empty };
        await server.WaitAssertion(() =>
        {
            var drawing = maps.CreateMap(out var drawingId, runMapInit: false);
            Assert.That(loader.TryLoadGrid(drawingId, file, out var plan), Is.True);
            foreach (var thing in Describe(entMan, plan!.Value.Owner))
            {
                if (!Spawns(entMan, thing.Uid, out var makes))
                    mapped.Add(thing.Root);
                else
                    spawners.Add((thing.Tile, makes));
            }

            entMan.DeleteEntity(drawing);
        });

        var spots = spawners.Select(spawner => spawner.Tile).ToHashSet();
        bool Rolled(Thing thing) => thing.Filled || spots.Contains(thing.Tile) && !mapped.Contains(thing.Root);

        var direct = new List<List<Thing>>();
        for (var i = 0; i < 2; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(loader.TryLoadGrid(map.MapId, file, out var loaded, offset: new Vector2(1000f, 0f)), Is.True);
                direct.Add(Describe(entMan, loaded!.Value.Owner));
                entMan.DeleteEntity(loaded.Value.Owner);
            });
            await pair.RunTicksSync(2);
        }

        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.5f);
            load = loads.Begin(file);
        });

        await Finish(pair, load);
        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            var staged = Describe(entMan, load.Grid!.Value);
            entMan.DeleteEntity(load.Grid.Value);
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);

            var expected = direct[0].Where(thing => !Rolled(thing)).ToList();
            var again = direct[1].Where(thing => !Rolled(thing)).ToList();
            var got = staged.Where(thing => !Rolled(thing)).ToList();
            Assert.That(Without(expected, again).Concat(Without(again, expected)), Is.Empty,
                "Two one-call loads differ here, so this test takes something for fixed that is rolled.");
            Assert.That(Without(expected, got).Select(thing => $"{thing.Line}; there now: {At(staged, thing.Tile)}"), Is.Empty,
                "Missing from the ship loaded over ticks.");
            Assert.That(Without(got, expected).Select(thing => $"{thing.Line}; in one call: {At(direct[0], thing.Tile)}"), Is.Empty,
                "Only on the ship loaded over ticks.");

            // A spawner left over, or none that made anything, would mean they never ran.
            Assert.That(staged.Count(thing => thing.Spawner), Is.EqualTo(direct[0].Count(thing => thing.Spawner)),
                "Spawners were left standing.");
            var made = staged.Where(thing => thing.Line == thing.Root && Rolled(thing)).ToList();
            if (direct.All(sample => sample.Any(Rolled)))
                Assert.That(staged.Any(Rolled), Is.True, "No spawner made anything.");

            // What a spawner made stands as it does on a hull loaded in one call: a gun is bolted down.
            foreach (var (tile, makes) in spawners)
            {
                foreach (var thing in made.Where(thing => thing.Tile == tile && makes.Contains(thing.Id)))
                {
                    var peers = direct.SelectMany(sample => sample)
                        .Where(peer => peer.Tile == tile && peer.Id == thing.Id && peer.Line == peer.Root)
                        .ToList();
                    if (peers.Count > 0)
                        Assert.That(peers.Select(peer => peer.Anchored), Does.Contain(thing.Anchored), thing.Line);
                }
            }
        });
    }

    /// <summary>
    /// Something aboard a ship. <c>Root</c> is the line of what it stands in, or its own; <c>Filled</c> says it came out of
    /// a fill that rolls, <c>Spawner</c> that it is itself a spawner.
    /// </summary>
    private sealed record Thing(EntityUid Uid, string Line, string Root, Vector2i Tile, string Id, bool Anchored, bool Filled, bool Spawner);

    /// <summary>What stands on a tile, for a message.</summary>
    private static string At(List<Thing> things, Vector2i tile)
    {
        var there = string.Join(", ", things.Where(thing => thing.Tile == tile && thing.Line == thing.Root).Select(thing => thing.Line));
        return there.Length > 0 ? there : "nothing";
    }

    /// <summary>The things of a list that another lacks, by their lines, counting repeats.</summary>
    private static List<Thing> Without(List<Thing> things, List<Thing> other)
    {
        var counts = other.GroupBy(thing => thing.Line).ToDictionary(group => group.Key, group => group.Count());
        var left = new List<Thing>();
        foreach (var thing in things)
        {
            if (counts.TryGetValue(thing.Line, out var count) && count > 0)
                counts[thing.Line] = count - 1;
            else
                left.Add(thing);
        }

        return left;
    }

    /// <summary>Whether something is a spawner, and the prototypes it names, as far as it names any.</summary>
    private static bool Spawns(IEntityManager entMan, EntityUid uid, out HashSet<string> makes)
    {
        makes = new HashSet<string>();
        if (!uid.IsValid())
            return false;

        if (entMan.TryGetComponent(uid, out RandomSpawnerComponent? random))
        {
            makes.UnionWith(random.Prototypes.Select(id => id.Id));
            makes.UnionWith(random.RarePrototypes.Select(id => id.Id));
            return true;
        }

        if (entMan.TryGetComponent(uid, out ConditionalSpawnerComponent? conditional))
        {
            makes.UnionWith(conditional.Prototypes.Select(id => id.Id));
            return true;
        }

        return entMan.HasComponent<EntityTableSpawnerComponent>(uid);
    }

    /// <summary>Whether what something is filled with at map init is left to chance.</summary>
    private static bool FillRolls(IEntityManager entMan, EntityUid uid)
    {
        if (entMan.HasComponent<EntityTableContainerFillComponent>(uid) || entMan.HasComponent<SurplusBundleComponent>(uid))
            return true;

        if (!entMan.TryGetComponent(uid, out StorageFillComponent? fill))
            return false;

        // Into a local first: the component lets other types read its list, not call into it.
        var contents = fill.Contents;
        return contents.Any(entry => entry.SpawnProbability < 1f || entry.GroupId != null || entry.MaxAmount > entry.Amount);
    }

    /// <summary>
    /// Each tile and each thing aboard: its prototype, what holds it, where it stands and whether it is anchored. Things
    /// already on their way out, such as atmos markers that have done their work, and sounds are left out.
    /// </summary>
    private static List<Thing> Describe(IEntityManager entMan, EntityUid grid)
    {
        var maps = entMan.System<SharedMapSystem>();
        var things = new List<Thing>();
        var tiles = maps.GetAllTiles(grid, entMan.GetComponent<MapGridComponent>(grid));
        while (tiles.MoveNext(out var floor))
        {
            var line = $"tile {floor.Value.GridIndices} {floor.Value.Tile.TypeId}";
            things.Add(new Thing(EntityUid.Invalid, line, line, floor.Value.GridIndices, "tile", true, false, false));
        }

        // The markers are gone, so what they said about their tiles has to be there. An uninitialised ship has none yet.
        if (entMan.TryGetComponent(grid, out WGAtmosFixTilesComponent? marked))
        {
            foreach (var (tile, mode) in marked.Modes)
            {
                things.Add(new Thing(EntityUid.Invalid, $"air {tile} {mode}", string.Empty, tile, "air", true, false, false));
            }
        }

        var containers = entMan.System<SharedContainerSystem>();
        var pending = new Stack<(EntityUid Uid, Thing? Holder, bool Filled)>();
        pending.Push((grid, null, false));
        while (pending.TryPop(out var parent))
        {
            var children = entMan.GetComponent<TransformComponent>(parent.Uid).ChildEnumerator;
            while (children.MoveNext(out var uid))
            {
                if (entMan.IsQueuedForDeletion(uid) || entMan.HasComponent<AudioComponent>(uid))
                    continue;

                var xform = entMan.GetComponent<TransformComponent>(uid);
                var id = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";
                var place = containers.TryGetContainingContainer((uid, xform, null), out var container)
                    ? $"in {container.ID}"
                    : $"at {xform.LocalPosition.X:0.00},{xform.LocalPosition.Y:0.00} turned {xform.LocalRotation.Degrees:0}";
                var line = $"{parent.Holder?.Line}/{id} {place}{(xform.Anchored ? " anchored" : string.Empty)}";
                var tile = parent.Holder?.Tile
                           ?? new Vector2i((int) MathF.Floor(xform.LocalPosition.X), (int) MathF.Floor(xform.LocalPosition.Y));
                var thing = new Thing(uid, line, parent.Holder?.Root ?? line, tile, id, xform.Anchored, parent.Filled,
                    Spawns(entMan, uid, out _));
                things.Add(thing);
                pending.Push((uid, thing, parent.Filled || FillRolls(entMan, uid)));
            }
        }

        return things;
    }

    /// <summary>A button finds the shutters on its channel though the hull is still paused, and working it moves them.</summary>
    [Test]
    public async Task AutoLinkedButtonWorksItsShutter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var path = new ResPath("/wg_grid_load_autolink.yml");
        var map = await pair.CreateTestMap();

        // Saved before map init, as a mapper saves a hull, and with no links in the file.
        WGGridLoad load = default!;
        await server.WaitAssertion(() =>
        {
            var drawing = maps.CreateMap(out var drawingId, runMapInit: false);
            var hull = maps.CreateGridEntity(drawingId);
            for (var x = 0; x < 4; x++)
            {
                maps.SetTile(hull, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            }

            entMan.SpawnAttachedTo(Button, new EntityCoordinates(hull.Owner, new Vector2(0.5f, 0.5f)));
            entMan.SpawnAttachedTo(Shutter, new EntityCoordinates(hull.Owner, new Vector2(2.5f, 0.5f)));
            Assert.That(server.System<MapLoaderSystem>().TrySaveGrid(hull.Owner, path), Is.True);
            entMan.DeleteEntity(drawing);
            load = loads.Begin(path);
        });

        await Finish(pair, load);
        EntityUid button = default, shutter = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            foreach (var uid in Aboard(entMan, load.Grid!.Value))
            {
                if (entMan.HasComponent<SignalSwitchComponent>(uid))
                    button = uid;
                else if (entMan.HasComponent<DoorComponent>(uid))
                    shutter = uid;
            }

            Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(button).LinkedPorts, Contains.Key(shutter));
            Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.EqualTo(DoorState.Open));
            entMan.EventBus.RaiseLocalEvent(button, new ActivateInWorldEvent(button, button, true));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.Not.EqualTo(DoorState.Open), "The button did nothing.");
            entMan.DeleteEntity(load.Grid!.Value);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GivenUpLoadLeavesNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();

        var before = 0;
        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.1f);
            before = entMan.EntityCount;
            load = loads.Begin(Hull);
        });

        for (var i = 0; i < 2000 && load.State != WGGridLoadState.Building; i++)
        {
            await Task.Delay(1);
            await pair.RunTicksSync(1);
        }

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Building), "The load never got under way, or finished too soon to give up.");
            Assert.That(entMan.EntityCount, Is.GreaterThan(before));
            loads.Abort(load);
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Failed));
            Assert.That(loads.Pending, Is.Zero);
            Assert.That(entMan.EntityCount, Is.EqualTo(before), "A load given up left entities behind.");
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    // The file is parsed on the thread pool, in real time, so the ticks can't run ahead of it.
    private static async Task Finish(TestPair pair, WGGridLoad load)
    {
        for (var i = 0; i < 20000 && !load.Finished; i++)
        {
            if (load.State == WGGridLoadState.Reading)
                await Task.Delay(1);
            await pair.RunTicksSync(1);
        }
    }

    private static List<EntityUid> Aboard(IEntityManager entMan, EntityUid grid)
    {
        var found = new List<EntityUid>();
        var pending = new Stack<EntityUid>();
        pending.Push(grid);
        while (pending.TryPop(out var parent))
        {
            var children = entMan.GetComponent<TransformComponent>(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                found.Add(child);
                pending.Push(child);
            }
        }

        return found;
    }
}
