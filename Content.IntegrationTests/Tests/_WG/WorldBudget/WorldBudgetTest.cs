#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Cleanup;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Numob;
using Content.Server._WG.WorldBudget;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cleanup;
using Content.Shared.Atmos.Rotting;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.WorldBudget;

/// <summary>What the server saves work on while it is busy, and that the jobs it slows down still do the same work.</summary>
[TestFixture]
[TestOf(typeof(WGWorldBudgetSystem))]
public sealed class WorldBudgetTest
{
    /// <summary>A limit every tick reaches.</summary>
    private const float AnyTick = 0.0001f;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGWorldBudgetFresh
  components:
  - type: Perishable

- type: entity
  id: WGWorldBudgetRotten
  components:
  - type: Damageable
    damageContainer: Biological
  - type: Perishable
  - type: Rotting
";

    [Test]
    public async Task OnlyABusyServerSavesWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var budget = server.System<WGWorldBudgetSystem>();

        await server.WaitRunTicks(5);
        Assert.Multiple(() =>
        {
            Assert.That(budget.TickMs, Is.GreaterThan(0f), "It doesn't know how long a tick takes.");
            Assert.That(budget.WaitShare, Is.EqualTo(1f));
            Assert.That(budget.ShipShare, Is.EqualTo(1f));
            Assert.That(budget.JobPace, Is.EqualTo(1));
        });

        await Busy(pair);
        Assert.Multiple(() =>
        {
            Assert.That(budget.WaitShare, Is.EqualTo(0.5f));
            Assert.That(budget.ShipShare, Is.EqualTo(0.33f));
            Assert.That(budget.JobPace, Is.EqualTo(WGWorldBudgetSystem.SlowPace));
        });

        // A share that isn't one shortens nothing, and no wait is cut to nothing.
        foreach (var (share, left) in new[] { (float.NaN, 1f), (0f, 1f), (-1f, 1f), (2f, 1f), (0.01f, WGWorldBudgetSystem.LeastShare) })
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGWorldBudgetCVars.WaitShare, share);
                server.CfgMan.SetCVar(WGWorldBudgetCVars.ShipShare, share);
            });
            Assert.That(budget.WaitShare, Is.EqualTo(left), $"With a share of {share}.");
            Assert.That(budget.ShipShare, Is.EqualTo(left), $"With a share of {share} for player ships.");
        }

        // A time that isn't a number is taken as the shortest. It would stay in the average until a restart.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGWorldBudgetCVars.AverageSeconds, float.NaN));
        await server.WaitRunTicks(3);
        Assert.That(budget.TickMs, Is.GreaterThan(0f), "The average is no longer a number.");

        // Each has its own limit.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGWorldBudgetCVars.JobsMs, 0f));
        await server.WaitRunTicks(3);
        Assert.Multiple(() =>
        {
            Assert.That(budget.JobPace, Is.EqualTo(1));
            Assert.That(budget.ShipShare, Is.LessThan(1f));
            Assert.That(budget.WaitShare, Is.LessThan(1f));
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(WGWorldBudgetCVars.ShipsMs, 0f));
        await server.WaitRunTicks(3);
        Assert.Multiple(() =>
        {
            Assert.That(budget.ShipShare, Is.EqualTo(1f));
            Assert.That(budget.WaitShare, Is.LessThan(1f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WhatNobodyIsNearIsPutAwaySooner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        EntityUid hull = default;
        var calm = 0;

        await server.WaitAssertion(() =>
        {
            calm = ChecksUntilCleaned(server.EntMan, Hull(server.EntMan, map));
            server.CfgMan.SetCVar(WGStasisCVars.Idle, 4f);
            server.CfgMan.SetCVar(WGStasisCVars.Enabled, true);
            hull = Hull(server.EntMan, map);
            stasis.EvaluateNow();
        });

        // Three of its four seconds with nobody near.
        await server.WaitRunTicks(pair.SecondsToTicks(3f));
        Assert.That(stasis.Grids, Contains.Key(hull), "Precondition: stasis watches the hull.");
        Assert.That(stasis.IsInStasis(hull), Is.False, "It slept before its time.");

        await Busy(pair);
        for (var i = 0; i < 3; i++)
        {
            await server.WaitPost(stasis.EvaluateNow);
            await server.WaitRunTicks(1);
        }

        Assert.That(stasis.IsInStasis(hull), Is.True, "It waited its whole time on a busy server.");

        await server.WaitAssertion(() =>
        {
            var busy = ChecksUntilCleaned(server.EntMan, Hull(server.EntMan, map));
            Assert.That(calm, Is.GreaterThan(2), "Precondition: a hull goes after a wait.");
            Assert.That(busy - 1, Is.EqualTo((calm - 1) / 2), "Grid cleanup didn't halve its wait.");
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        await pair.CleanReturnAsync();
    }

    /// <summary>An NPC's body, litter and the empty ship of a player wait less too. All three are past half of their wait here.</summary>
    [Test]
    public async Task BodiesLitterAndPlayerShipsWaitLess()
    {
        const float wait = 20f;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var bodies = server.System<WGBodyCleanupSystem>();
        var litter = server.System<WGLitterCleanupSystem>();
        var map = await pair.CreateTestMap();
        var floor = map.Grid.Owner;
        EntityUid body = default, ship = default;

        await PlanetFixture.LayTiles(pair, floor, Vector2i.Zero, new Vector2i(9, 3));
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CCVars.NPCEnabled, false);
            cfg.SetCVar(WGFloorCleanupCVars.BodyMinutes, wait / 60f);
            cfg.SetCVar(WGFloorCleanupCVars.LitterMinutes, wait / 60f);
            cfg.SetCVar(WGFloorCleanupCVars.LitterBudgetMs, 5f);
            cfg.SetCVar(WGStasisCVars.PlayerIdle, wait);
            cfg.SetCVar(WGStasisCVars.Enabled, true);

            body = entMan.SpawnAttachedTo("MobMercenarySoldierPistol", new EntityCoordinates(floor, new Vector2(2.5f, 1.5f)));
            ship = Hull(entMan, map);
            entMan.AddComponent<ShuttleDeedComponent>(ship);
            litter.PassNow();
        });

        // What lies on a floor at the first look is part of the place, and what dies as soon as it is made was put there dead.
        await server.WaitRunTicks(40);
        await server.WaitPost(() =>
        {
            server.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            entMan.SpawnAttachedTo("FoodPacketBoritosTrash", new EntityCoordinates(floor, new Vector2(6.5f, 1.5f)));
        });

        await Pass();
        await server.WaitRunTicks(pair.SecondsToTicks(wait * 0.55f));
        var counted = litter.WouldTake;
        await Pass();
        Assert.Multiple(() =>
        {
            Assert.That(entMan.GetComponent<WGNpcBodyComponent>(body).Counted, Is.False, "The body went before its time.");
            Assert.That(litter.WouldTake, Is.EqualTo(counted), "The litter went before its time.");
            Assert.That(stasis.Grids[ship].Policy, Is.EqualTo(WGStasisPolicy.PlayerShip), "Precondition: a player owns the ship.");
            Assert.That(stasis.IsAsleep(ship), Is.False, "The ship slept before its time.");
        });

        await Busy(pair);
        await Pass();
        Assert.Multiple(() =>
        {
            Assert.That(entMan.GetComponent<WGNpcBodyComponent>(body).Counted, Is.True, "The body waited its whole time on a busy server.");
            Assert.That(litter.WouldTake, Is.EqualTo(counted + 1), "The litter waited its whole time on a busy server.");
            Assert.That(stasis.IsInStasis(ship), Is.True, "The ship waited its whole time on a busy server.");
        });

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGStasisCVars.PlayerIdle, WGStasisCVars.PlayerIdle.DefaultValue);
            server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
        });
        await pair.CleanReturnAsync();
        return;

        // Both cleanups start as dry runs, which count what they would take.
        async Task Pass()
        {
            await server.WaitPost(() =>
            {
                bodies.PassNow();
                litter.PassNow();
                stasis.EvaluateNow();
            });
            await server.WaitRunTicks(45);
        }
    }

    /// <summary>Rotting half as often rots as far and hurts as much.</summary>
    [Test]
    public async Task RottingKeepsItsTotals()
    {
        const int seconds = 40;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid fresh = default, rotten = default;

        await server.WaitPost(() =>
        {
            fresh = entMan.Spawn("WGWorldBudgetFresh", MapCoordinates.Nullspace);
            rotten = entMan.Spawn("WGWorldBudgetRotten", MapCoordinates.Nullspace);
#pragma warning disable RA0002 // As rotting does when it starts.
            entMan.GetComponent<RottingComponent>(rotten).NextRotUpdate = server.Timing.CurTime;
#pragma warning restore RA0002
        });

        var calm = await Rot();
        await Busy(pair);
        var busy = await Rot();

        // Either measures from one of its updates to another, so it can be off by one: five seconds, or ten.
        Assert.Multiple(() =>
        {
            Assert.That(calm.Perished, Is.EqualTo(seconds).Within(5));
            Assert.That(busy.Perished, Is.EqualTo(seconds).Within(10));
            Assert.That(busy.Damage / busy.Rotted, Is.EqualTo(calm.Damage / calm.Rotted).Within(0.001), "A second of rot did another damage.");
            Assert.That(busy.Rotted, Is.EqualTo(seconds).Within(10));
            Assert.That(busy.Steps, Is.LessThan(calm.Steps), "It rotted just as often.");
        });

        await pair.CleanReturnAsync();
        return;

        async Task<(double Perished, double Rotted, double Damage, int Steps)> Rot()
        {
            var start = State();
            var last = start.Rotted;
            var steps = 0;
            for (var i = 0; i < seconds; i++)
            {
                await server.WaitRunTicks(server.Timing.TickRate);
                var now = State().Rotted;
                if (now > last)
                    steps++;

                last = now;
            }

            var end = State();
            return (end.Perished - start.Perished, end.Rotted - start.Rotted, end.Damage - start.Damage, steps);
        }

        (double Perished, double Rotted, double Damage) State() =>
        (
            entMan.GetComponent<PerishableComponent>(fresh).RotAccumulator.TotalSeconds,
            entMan.GetComponent<RottingComponent>(rotten).TotalRotTime.TotalSeconds,
            entMan.GetComponent<DamageableComponent>(rotten).TotalDamage.Double()
        );
    }

    /// <summary>An NPC nobody is near thinks half as often, and is still given all the time that went by.</summary>
    [Test]
    public async Task NpcsNobodyIsNearThinkHalfAsOften()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ai = server.System<NumobSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        MobSensesComponent senses = default!;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 3, 3);
            mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1), true);
            senses = entMan.GetComponent<MobSensesComponent>(mob);
            Assert.That(ai.KeepAwake(mob, false, unhurried: true), Is.True);
            Assert.That(senses.LowEnergy, Is.True, "Precondition: it is in low energy.");
            Assert.That(Gap(), Is.EqualTo(senses.LowEnergyThink));
        });

        await Busy(pair);
        await server.WaitAssertion(() =>
        {
            senses.LowEnergy = true;
            Assert.That(Gap(), Is.EqualTo(senses.LowEnergyThink * WGWorldBudgetSystem.SlowPace));
            Assert.That(senses.ThinkElapsed, Is.GreaterThan(1f / server.Timing.TickRate), "It wasn't given the time since its last think.");
        });

        await pair.CleanReturnAsync();
        return;

        // Has it think now, and says how long it then waits.
        TimeSpan Gap()
        {
            senses.NextThink = TimeSpan.Zero;
            Assert.That(ai.Thinks(mob, 1f / server.Timing.TickRate, out _), Is.True);
            return senses.NextThink - server.Timing.CurTime;
        }
    }

    /// <summary>Has the server count as busy, however short its ticks are.</summary>
    private static async Task Busy(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGWorldBudgetCVars.AverageSeconds, 1f);
            pair.Server.CfgMan.SetCVar(WGWorldBudgetCVars.WaitsMs, AnyTick);
            pair.Server.CfgMan.SetCVar(WGWorldBudgetCVars.ShipsMs, AnyTick);
            pair.Server.CfgMan.SetCVar(WGWorldBudgetCVars.JobsMs, AnyTick);
        });
        await pair.Server.WaitRunTicks(3);
    }

    /// <summary>A worthless, unpowered hull with its IFF label hidden, big enough for the full wait.</summary>
    private static EntityUid Hull(IEntityManager entMan, TestMapData map)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        entMan.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, new Vector2(300f, 0f));
        for (var x = 0; x < 4; x++)
        {
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        entMan.EnsureComponent<IFFComponent>(grid.Owner);
        entMan.System<ShuttleSystem>().AddIFFFlag(grid.Owner, IFFFlags.HideLabel);
        return grid.Owner;
    }

    /// <summary>How many looks it takes grid cleanup to take the hull, which is deleted then.</summary>
    private static int ChecksUntilCleaned(IEntityManager entMan, EntityUid hull)
    {
        var cleanup = entMan.System<GridCleanupSystem>();
        for (var i = 1; i < 100; i++)
        {
            if (!cleanup.WGShouldEntityCleanup(hull))
                continue;

            entMan.DeleteEntity(hull);
            return i;
        }

        Assert.Fail("Grid cleanup never took the hull.");
        return 0;
    }
}
