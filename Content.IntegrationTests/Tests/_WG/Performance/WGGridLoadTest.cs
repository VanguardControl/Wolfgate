#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Performance;
using Content.Shared._WG.CCVar;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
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
    private const int Samples = 3;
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

    /// <summary>Loads a ship a few times in one call and once over many ticks, and compares them as they arrive.</summary>
    private static async Task Compare(TestPair pair, ResPath file)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();
        var loader = server.System<MapLoaderSystem>();
        var map = await pair.CreateTestMap();

        // Spawners and filled lockers roll their own; what every one-call load has is what the ship is.
        var samples = new List<List<string>>();
        for (var i = 0; i < Samples; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(loader.TryLoadGrid(map.MapId, file, out var direct, offset: new Vector2(1000f, 0f)), Is.True);
                samples.Add(Describe(entMan, server.System<SharedMapSystem>(), direct!.Value.Owner));
                entMan.DeleteEntity(direct.Value.Owner);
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
            var staged = Describe(entMan, server.System<SharedMapSystem>(), load.Grid!.Value);
            entMan.DeleteEntity(load.Grid.Value);
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);

            var steady = samples.Aggregate((a, b) => Without(a, Without(a, b)));
            Assert.That(Without(steady, staged), Is.Empty, "Missing from the ship loaded over ticks.");
            var most = samples.Max(sample => sample.Count);
            var least = samples.Min(sample => sample.Count);
            var rolled = Without(staged, steady);
            if (samples.All(sample => sample.Count == steady.Count))
                Assert.That(rolled, Is.Empty, "Only on the ship loaded over ticks.");
            else
                Assert.That(staged.Count, Is.InRange((int) (least * 0.95f), (int) (most * 1.05f)),
                    $"Rolled differently by more than chance: {string.Join("; ", rolled)}");
        });
    }

    /// <summary>The lines of a list that another lacks, counting repeats.</summary>
    private static List<string> Without(List<string> lines, List<string> other)
    {
        var counts = other.GroupBy(line => line).ToDictionary(group => group.Key, group => group.Count());
        var left = new List<string>();
        foreach (var line in lines)
        {
            if (counts.TryGetValue(line, out var count) && count > 0)
                counts[line] = count - 1;
            else
                left.Add(line);
        }

        return left;
    }

    /// <summary>
    /// A line for each tile and for each thing aboard: its prototype, what holds it, where it stands and whether it is
    /// anchored. Things already on their way out, such as atmos markers that have done their work, and sounds are left out.
    /// </summary>
    private static List<string> Describe(IEntityManager entMan, SharedMapSystem maps, EntityUid grid)
    {
        var lines = new List<string>();
        var tiles = maps.GetAllTiles(grid, entMan.GetComponent<MapGridComponent>(grid));
        while (tiles.MoveNext(out var floor))
        {
            lines.Add($"tile {floor.Value.GridIndices} {floor.Value.Tile.TypeId}");
        }

        // The markers are gone, so what they said about their tiles has to be there.
        if (entMan.TryGetComponent(grid, out WGAtmosFixTilesComponent? marked))
        {
            foreach (var (tile, mode) in marked.Modes)
            {
                lines.Add($"air {tile} {mode}");
            }
        }

        var containers = entMan.System<SharedContainerSystem>();
        var pending = new Stack<(EntityUid Uid, string Path)>();
        pending.Push((grid, string.Empty));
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
                var line = $"{parent.Path}/{id} {place}{(xform.Anchored ? " anchored" : string.Empty)}";
                lines.Add(line);
                pending.Push((uid, line));
            }
        }

        return lines;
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
