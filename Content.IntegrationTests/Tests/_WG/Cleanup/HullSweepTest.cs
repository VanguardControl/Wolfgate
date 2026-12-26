#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Cleanup;
using Content.Server._WG.ColdStorage;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cleanup;
using Content.Shared.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>A wreck that has slept long enough and is nobody's goes; one anybody could have a claim to stays.</summary>
[TestFixture]
[TestOf(typeof(WGHullSweepSystem))]
public sealed class HullSweepTest
{
    [Test]
    public async Task OnlyAHullThatIsNobodysGoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var sweep = server.System<WGHullSweepSystem>();
        var map = await pair.CreateTestMap();
        var swept = sweep.Swept;
        EntityUid nobodys = default, touched = default, deeded = default, bought = default;

        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CCVars.NPCEnabled, false);
            cfg.SetCVar(WGStasisCVars.Idle, 0f);
            cfg.SetCVar(WGStasisCVars.Budget, 1000f);
            cfg.SetCVar(WGCleanupCVars.HullSweepAfter, 0f);
            cfg.SetCVar(WGStasisCVars.Enabled, true);

            // The test map's own grid is a hull like any other.
            entMan.EnsureComponent<WGHullTouchedComponent>(map.Grid);

            nobodys = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            touched = BuildHull(pair, map.MapId, new Vector2(600f, 0f), out _);
            entMan.EnsureComponent<WGHullTouchedComponent>(touched);
            deeded = BuildHull(pair, map.MapId, new Vector2(900f, 0f), out _);
            entMan.EnsureComponent<ShuttleDeedComponent>(deeded);
            bought = BuildHull(pair, map.MapId, new Vector2(1200f, 0f), out var item);
            entMan.EnsureComponent<VendingMachinePurchaseComponent>(item);
        });

        try
        {
            for (var i = 0; i < 3; i++)
            {
                await server.WaitPost(stasis.EvaluateNow);
                await server.WaitRunTicks(1);
            }

            await server.WaitAssertion(() => Assert.That(stasis.IsInStasis(nobodys), Is.True, "Precondition: the wreck is asleep."));

            // Off, it takes nothing.
            await server.WaitPost(sweep.SweepNow);
            await server.WaitRunTicks(pair.SecondsToTicks(2f));
            await server.WaitAssertion(() => Assert.That(entMan.Deleted(nobodys), Is.False, "A hull went with the sweep off."));

            // A second asleep is long enough now. A dry run lists what would go and deletes nothing.
            await server.WaitPost(() =>
            {
                Assert.That(server.CfgMan.GetCVar(WGCleanupCVars.HullSweepDryRun), Is.True, "The sweep doesn't start as a dry run.");
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, 1f / 60f);
                sweep.SweepNow();
            });
            await server.WaitRunTicks(30);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.Deleted(nobodys), Is.False, "A dry run deleted a hull.");
                    Assert.That(sweep.Swept, Is.EqualTo(swept), "A dry run counted a hull as deleted.");
                    Assert.That(sweep.WouldSweep.Keys, Is.EquivalentTo(new[] { nobodys }), "The dry run listed the wrong hulls.");
                });
            });

            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepDryRun, false);
                sweep.SweepNow();
            });

            for (var tick = 0; tick < 300 && !entMan.Deleted(nobodys); tick++)
            {
                await server.WaitRunTicks(1);
            }

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.Deleted(nobodys), Is.True, "A wreck that is nobody's was kept.");
                    Assert.That(entMan.Deleted(touched), Is.False, "A hull a player had been at was deleted.");
                    Assert.That(entMan.Deleted(deeded), Is.False, "A deeded hull was deleted.");
                    Assert.That(entMan.Deleted(bought), Is.False, "A hull with something bought aboard was deleted.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's body marks the hull it is near, and nothing further off.</summary>
    [Test]
    public async Task APlayerNearAHullMarksIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid near = default, far = default;

        await server.WaitPost(() =>
        {
            near = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            far = BuildHull(pair, map.MapId, new Vector2(400f, 0f), out _);
        });

        await Planets.PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(300f - WGHullSweepSystem.TouchRange / 2f, 2f));
        await pair.RunTicksSync(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(near), Is.True, "A hull within a player's reach wasn't marked.");
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(far), Is.False, "A hull a hundred metres off was marked.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A square hull with a wall and a loose item on it; call on the server thread.</summary>
    private static EntityUid BuildHull(TestPair pair, MapId mapId, Vector2 position, out EntityUid item)
    {
        var entMan = pair.Server.EntMan;
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(mapId);
        pair.Server.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 5; x++)
        for (var y = 0; y < 5; y++)
            tiles.Add((new Vector2i(x, y), pair.TestMap!.Tile.Tile));

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, new Vector2(4.5f, 4.5f)));
        item = entMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 2.5f)));
        return grid.Owner;
    }
}
