#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Drydock;
using Content.Server._WG.ShipCondition;
using Content.Server.Construction.Completions;
using Content.Shared._WG.ShipCondition;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Damage;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipCondition;

/// <summary>A ship's condition falls with what it loses, comes back with repairs, and is read within a budget.</summary>
[TestFixture]
[TestOf(typeof(WGShipConditionSystem))]
public sealed class ShipConditionTest
{
    /// <summary>Side of the square test ship, in tiles.</summary>
    private const int Size = 6;

    private const string Wall = "WallSolid";
    private const string Engine = "Thruster";

    /// <summary>No record means unknown; the first answer is unknown too, then a whole ship reads 1.</summary>
    [Test]
    public async Task WholeShipAndNoRecord()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            SpawnRow(pair, grid, Wall, 1, 4);
            SpawnRow(pair, grid, Engine, 3, 2);
        });
        Assert.That(await Read(pair, grid), Is.Null, "A ship without a repair record has no known condition.");

        await server.WaitPost(() => server.System<ShipRepairSystem>().GenerateRepairData(grid));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
            Assert.That(server.System<WGShipConditionSystem>().Ask(grid), Is.Null, "The first ask must not scan the ship."));

        var whole = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(whole.Overall, Is.EqualTo(1f).Within(0.001f));
            Assert.That(whole.Hull, Is.EqualTo(1f));
            Assert.That(whole.Walls, Is.EqualTo(1f));
            Assert.That(whole.Engines, Is.EqualTo(1f));
            Assert.That(whole.Weapons, Is.EqualTo(WGShipCondition.NotFitted), "The ship was recorded without guns.");
            Assert.That(whole.Shields, Is.EqualTo(WGShipCondition.NotFitted), "The ship was recorded without shields.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lost tiles count until they are laid again, and another closed floor in their place will do.</summary>
    [Test]
    public async Task TilesLostAndLaidAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
        });
        Assert.That((await Known(pair, grid)).Hull, Is.EqualTo(1f));

        await server.WaitPost(() => SetColumn(pair, grid, Size - 1, Tile.Empty));
        var holed = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(holed.Hull, Is.EqualTo((Size - 1f) / Size).Within(0.001f));
            Assert.That(holed.Overall, Is.EqualTo(holed.Hull).Within(0.001f), "Hull is all this ship has.");
        });

        await server.WaitPost(() =>
        {
            var wood = server.ResolveDependency<ITileDefinitionManager>()["FloorWood"].TileId;
            SetColumn(pair, grid, Size - 1, new Tile(wood));
        });
        Assert.That((await Known(pair, grid)).Hull, Is.EqualTo(1f), "A floor of another kind is no damage.");

        await pair.CleanReturnAsync();
    }

    /// <summary>Destroyed walls count as gone, damaged ones in part, and walls built by hand make up for lost ones.</summary>
    [Test]
    public async Task WallsLostDamagedAndRebuiltByHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var walls = Array.Empty<EntityUid>();

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            walls = SpawnRow(pair, grid, Wall, 1, 4);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
        });
        Assert.That((await Known(pair, grid)).Walls, Is.EqualTo(1f));

        await server.WaitPost(() =>
        {
            em.DeleteEntity(walls[0]);
            em.DeleteEntity(walls[1]);
        });
        var broken = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(broken.Walls, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(broken.Hull, Is.EqualTo(1f));
            Assert.That(broken.Overall, Is.LessThan(1f));
        });

        await server.WaitPost(() =>
        {
            Spawn(pair, grid, Wall, new Vector2i(0, 1));
            Spawn(pair, grid, Wall, new Vector2i(1, 1));
        });
        Assert.That((await Known(pair, grid)).Walls, Is.EqualTo(1f), "Walls built back by hand should count.");

        await server.WaitAssertion(() =>
        {
            var damage = em.GetComponent<DamageableComponent>(walls[2]);
            server.System<DamageableSystem>().SetAllDamage(walls[2], damage, 1);
            Assert.That(damage.TotalDamage.Float(), Is.GreaterThan(0f), "Precondition: the wall is damaged.");
        });
        Assert.That((await Known(pair, grid)).Walls, Is.LessThan(1f).And.GreaterThan(0.75f), "A damaged wall should count in part.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A lost engine counts until the drydock's own repair work brings it back.</summary>
    [Test]
    public async Task EngineLostAndRepaired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var engines = Array.Empty<EntityUid>();

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            engines = SpawnRow(pair, grid, Engine, 3, 2);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
        });
        Assert.That((await Known(pair, grid)).Engines, Is.EqualTo(1f));

        await server.WaitPost(() => server.EntMan.DeleteEntity(engines[0]));
        var broken = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(broken.Engines, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(broken.Overall, Is.LessThan(1f));
        });

        await server.WaitPost(() =>
        {
            var drydock = server.System<WGDrydockSystem>();
            foreach (var item in drydock.BuildFreeRepairItems(grid))
                drydock.ApplyItem(grid, item);
        });
        var repaired = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(repaired.Engines, Is.EqualTo(1f));
            Assert.That(repaired.Overall, Is.EqualTo(1f).Within(0.001f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A few walls taken down with tools are a refit and no damage, but a ship taken apart isn't whole.</summary>
    [Test]
    public async Task TakenDownByHandIsExcusedUpToAShare()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var walls = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            walls.AddRange(SpawnRow(pair, grid, Wall, 1, 4));
            walls.AddRange(SpawnRow(pair, grid, Wall, 3, 4));
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
        });
        Assert.That((await Known(pair, grid)).Walls, Is.EqualTo(1f));

        await server.WaitPost(() => TakeDown(pair, walls.Take(2)));
        Assert.That((await Known(pair, grid)).Walls, Is.EqualTo(1f), "Two of eight walls taken down is a refit.");

        await server.WaitPost(() => TakeDown(pair, walls.Skip(2)));
        Assert.That((await Known(pair, grid)).Walls, Is.Zero, "A ship with every wall taken down isn't whole.");

        await pair.CleanReturnAsync();
    }

    /// <summary>The hull of a ship broken in two keeps counting what broke off; the piece has no condition of its own.</summary>
    [Test]
    public async Task SplitShipCountsWhatBrokeOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var piece = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            SetFloor(pair, grid, 10);
            Spawn(pair, grid, Engine, new Vector2i(1, 1));
            Spawn(pair, grid, Engine, new Vector2i(9, 1));
            server.System<ShipRepairSystem>().GenerateRepairData(grid);

            var cut = Enumerable.Range(0, 10).Select(y => (new Vector2i(7, y), Tile.Empty)).ToList();
            server.System<SharedMapSystem>().SetTiles(grid, em.GetComponent<MapGridComponent>(grid), cut);

            var sections = em.EntityQueryEnumerator<WGHullSectionComponent>();
            while (sections.MoveNext(out var uid, out var section))
            {
                if (section.Hull == grid)
                    piece = uid;
            }

            Assert.That(piece, Is.Not.EqualTo(EntityUid.Invalid), "Precondition: the cut splits the ship.");
        });

        var hull = await Known(pair, grid);
        Assert.Multiple(() =>
        {
            Assert.That(hull.Hull, Is.EqualTo(0.7f).Within(0.001f));
            Assert.That(hull.Engines, Is.EqualTo(0.5f).Within(0.001f), "The engine on the piece is lost to the hull.");
        });
        Assert.That(await Read(pair, piece), Is.Null, "A broken-off piece has no record of its own.");

        await pair.CleanReturnAsync();
    }

    /// <summary>Many ships asked about at once are read over several ticks, and not again while nothing changes.</summary>
    [Test]
    public async Task ManyShipsStayWithinTheBudget()
    {
        const int ships = 30;
        const int side = 20;
        // A chunk is finished once begun, so a tick may pass its budget by one.
        const int most = WGShipConditionSystem.ChecksPerTick + 25;

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var system = server.System<WGShipConditionSystem>();
        var grids = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            for (var i = 0; i < ships; i++)
            {
                EntityUid grid = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);
                server.System<SharedTransformSystem>().SetWorldPosition(grid, new Vector2(50 * (i + 1), 0));
                SetFloor(pair, grid, side);
                server.System<ShipRepairSystem>().GenerateRepairData(grid);
                grids.Add(grid);
            }
        });
        await pair.RunTicksSync(2);

        await server.WaitPost(() => grids.ForEach(grid => system.Ask(grid)));
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(grids.Count(grid => system.Ask(grid) == null), Is.GreaterThan(ships / 2), "Every ship was read in one tick.");
            Assert.That(system.ChecksLastTick, Is.LessThanOrEqualTo(most));
        });

        // Enough for every tile of every ship, with room to spare.
        for (var tick = 0; tick < 2 * ships * side * side / WGShipConditionSystem.ChecksPerTick; tick++)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() => Assert.That(system.ChecksLastTick, Is.LessThanOrEqualTo(most)));
        }

        await server.WaitAssertion(() =>
        {
            foreach (var grid in grids)
                Assert.That(system.Ask(grid)?.Overall, Is.EqualTo(1f).Within(0.001f));
        });

        await WaitForNextRead(pair);
        await server.WaitPost(() => grids.ForEach(grid => system.Ask(grid)));
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() => Assert.That(system.ChecksLastTick, Is.Zero, "Ships that didn't change were read again."));

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship is read at most once per interval, however often it changes and is asked about.</summary>
    [Test]
    public async Task ChangesWaitForTheInterval()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var system = server.System<WGShipConditionSystem>();

        await server.WaitPost(() =>
        {
            SetFloor(pair, grid, Size);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
        });
        Assert.That((await Known(pair, grid)).Hull, Is.EqualTo(1f));

        await server.WaitPost(() =>
        {
            SetColumn(pair, grid, Size - 1, Tile.Empty);
            system.Ask(grid);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
            Assert.That(system.Ask(grid)?.Hull, Is.EqualTo(1f), "The ship was read again before its interval was over."));

        Assert.That((await Known(pair, grid)).Hull, Is.LessThan(1f));

        await pair.CleanReturnAsync();
    }

    /// <summary>Asks, lets the reading run and asks again, once any earlier reading's interval is over.</summary>
    private static async Task<WGShipCondition?> Read(TestPair pair, EntityUid grid)
    {
        var system = pair.Server.System<WGShipConditionSystem>();
        WGShipCondition? condition = null;

        await WaitForNextRead(pair);
        await pair.Server.WaitPost(() => system.Ask(grid));
        await pair.RunTicksSync(5);
        await pair.Server.WaitPost(() => condition = system.Ask(grid));
        return condition;
    }

    private static async Task<WGShipCondition> Known(TestPair pair, EntityUid grid)
    {
        var condition = await Read(pair, grid);
        Assert.That(condition, Is.Not.Null, "The ship's condition should be known.");
        return condition!.Value;
    }

    private static async Task WaitForNextRead(TestPair pair)
    {
        await pair.RunSeconds((float) WGShipConditionSystem.ReadInterval.TotalSeconds + 0.5f);
    }

    /// <summary>Removes parts as finishing their deconstruction does.</summary>
    private static void TakeDown(TestPair pair, IEnumerable<EntityUid> parts)
    {
        foreach (var part in parts)
            new DeleteEntity().PerformAction(part, null, pair.Server.EntMan);
    }

    private static void SetFloor(TestPair pair, EntityUid grid, int size)
    {
        Drydock.DrydockTest.SetFloor(pair, grid, size);
    }

    private static void SetColumn(TestPair pair, EntityUid grid, int x, Tile tile)
    {
        var tiles = Enumerable.Range(0, Size).Select(y => (new Vector2i(x, y), tile)).ToList();
        pair.Server.System<SharedMapSystem>().SetTiles(grid, pair.Server.EntMan.GetComponent<MapGridComponent>(grid), tiles);
    }

    private static EntityUid Spawn(TestPair pair, EntityUid grid, string proto, Vector2i tile)
    {
        return Drydock.DrydockTest.SpawnAnchored(pair, grid, proto, tile);
    }

    /// <summary>Spawns parts side by side from the left edge of a row.</summary>
    private static EntityUid[] SpawnRow(TestPair pair, EntityUid grid, string proto, int y, int count)
    {
        return Enumerable.Range(0, count).Select(x => Spawn(pair, grid, proto, new Vector2i(x, y))).ToArray();
    }
}
