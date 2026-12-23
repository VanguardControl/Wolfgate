#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.DockingTube;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.DockingTube;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.DockingTube;

// Rough use of a docking tube: people in the way, jumps, cut hulls, spammed buttons and locked ships.
public sealed partial class WGDockingTubeTest
{
    private sealed record Ship(Entity<MapGridComponent> Grid, Entity<WGDockingTubeComponent> Tube, Vector2i Out);

    /// <summary>A walled room full of air anywhere on a map, turned any way, with its housing in any wall.</summary>
    private static async Task<Ship> MakeShip(TestPair pair, MapId map, Vector2 at, Angle turn, Direction side = Direction.South,
        int edge = Edge, bool air = true)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        Entity<MapGridComponent> grid = default;
        EntityUid tube = default;
        var outward = side.ToIntVec();
        var hatch = side switch
        {
            Direction.South => new Vector2i(3, 0),
            Direction.North => new Vector2i(3, edge),
            Direction.East => new Vector2i(edge, 3),
            _ => new Vector2i(0, 3),
        };

        await server.WaitPost(() =>
        {
            grid = maps.CreateGridEntity(map);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= edge; x++)
            {
                for (var y = 0; y <= edge; y++)
                    tiles.Add((new Vector2i(x, y), new Tile(1)));
            }

            maps.SetTiles(grid.Owner, grid.Comp, tiles);
            server.System<SharedTransformSystem>().SetWorldPositionRotation(grid, at, turn);
            foreach (var (index, _) in tiles)
            {
                if ((index.X == 0 || index.X == edge || index.Y == 0 || index.Y == edge) && index != hatch)
                    entMan.SpawnAttachedTo("WallSolid", At(grid, index));
            }

            tube = entMan.SpawnAttachedTo("WGDockingTube", At(grid, hatch), rotation: side.ToAngle());
            Power(entMan, tube, true);
            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
        });
        await server.WaitRunTicks(30);
        if (air)
        {
            await server.WaitPost(() =>
            {
                var atmos = server.System<AtmosphereSystem>();
                for (var x = 1; x < edge; x++)
                {
                    for (var y = 1; y < edge; y++)
                        atmos.GetTileMixture(grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            });
        }

        await pair.RunSeconds(2);
        return new Ship(grid, (tube, entMan.GetComponent<WGDockingTubeComponent>(tube)), outward);
    }

    private static void Power(IEntityManager entMan, EntityUid uid, bool on)
    {
        var power = entMan.GetComponent<ApcPowerReceiverComponent>(uid);
        power.NeedsPower = !on;
        power.Powered = on;
    }

    private static Entity<DockingComponent> Dock(IEntityManager entMan, EntityUid uid) => (uid, entMan.GetComponent<DockingComponent>(uid));

    private static async Task Extend(TestPair pair, Ship ship)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGDockingTubeSystem>().TryExtend(ship.Tube), Is.True, "It won't extend."));
        for (var i = 0; i < 60 && ship.Tube.Comp.State != WGDockingTubeState.Out; i++)
            await pair.RunSeconds(0.5f);
        Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
    }

    /// <summary>No passage floor or piece anywhere without a tube that owns it.</summary>
    private static void AssertNoLeftovers(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var floor = server.ResolveDependency<ITileDefinitionManager>()[WGDockingTubeFloor.Id.Id].TileId;
        var owned = new HashSet<(EntityUid, Vector2i)>();
        var parts = new HashSet<EntityUid>();
        var tubes = entMan.AllEntityQueryEnumerator<WGDockingTubeComponent, TransformComponent>();
        while (tubes.MoveNext(out _, out var comp, out var xform))
        {
            parts.UnionWith(comp.Sections);
            if (comp.FittedPort is { } port)
                parts.Add(port);
            if (xform.GridUid is not { } gridUid)
                continue;
            var tile = maps.TileIndicesFor(gridUid, entMan.GetComponent<MapGridComponent>(gridUid), xform.Coordinates);
            for (var i = 1; i <= comp.Sections.Count; i++)
                owned.Add((gridUid, tile + xform.LocalRotation.GetCardinalDir().ToIntVec() * i));
        }

        var grids = entMan.AllEntityQueryEnumerator<MapGridComponent>();
        while (grids.MoveNext(out var uid, out var grid))
        {
            foreach (var tile in maps.GetAllTiles(uid, grid).ToList())
            {
                if (tile.Tile.TypeId == floor)
                    Assert.That(owned, Does.Contain((uid, tile.GridIndices)), $"Stray passage floor at {tile.GridIndices} on {uid}.");
            }
        }

        var query = entMan.AllEntityQueryEnumerator<WGDockingTubePartComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!entMan.IsQueuedForDeletion(uid))
                Assert.That(parts, Does.Contain(uid), $"Stray piece {entMan.ToPrettyString(uid)}.");
        }
    }

    /// <summary>A button held down, or a fast signal loop, must not work the passage faster than its own pace.</summary>
    [Test]
    public async Task SpammedButtonKeepsThePace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        var steps = 0;
        var last = 0;
        const int seconds = 10;
        for (var i = 0; i < seconds * 30; i++)
        {
            await server.WaitPost(() =>
            {
                if (ship.Tube.Comp.State == WGDockingTubeState.Stowed)
                    tubes.TryExtend(ship.Tube);
                else
                    tubes.TryRetract(ship.Tube);
            });
            await pair.RunTicksSync(1);
            steps += Math.Abs(ship.Tube.Comp.Sections.Count - last);
            last = ship.Tube.Comp.Sections.Count;
        }

        await server.WaitAssertion(() => AssertNoLeftovers(server));
        Assert.That(steps, Is.LessThanOrEqualTo(seconds + 2), "The passage moves faster than a tile a second.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A second passage beside the first is no hull that someone built onto it.</summary>
    [Test]
    public async Task TwoSideBySideComeInOnTheirOwn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        Entity<WGDockingTubeComponent> second = default;
        await server.WaitPost(() =>
        {
            foreach (var wall in server.System<SharedMapSystem>().GetAnchoredEntities(ship.Grid.Owner, ship.Grid.Comp, new Vector2i(4, 0)).ToList())
                entMan.DeleteEntity(wall);
            var uid = entMan.SpawnAttachedTo("WGDockingTube", At(ship.Grid, new Vector2i(4, 0)));
            second = (uid, entMan.GetComponent<WGDockingTubeComponent>(uid));
            Power(entMan, uid, true);
        });
        await Extend(pair, ship);
        await Extend(pair, ship with { Tube = second });
        await server.WaitAssertion(() => Assert.That(tubes.TryRetract(ship.Tube), Is.True, "The first can't come in while the second is out beside it."));
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(second.Comp.Sections, Has.Count.EqualTo(4));
            Assert.That(second.Comp.Torn, Is.False);
            AssertNoLeftovers(server);
            Assert.That(tubes.TryRetract(second), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
