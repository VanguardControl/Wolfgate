#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Numob;
using Content.Server._WG.WorldBudget;
using Content.Server.Shuttles.Systems;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Damage;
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
            Assert.That(budget.JobPace, Is.EqualTo(1));
        });

        await Busy(pair);
        Assert.Multiple(() =>
        {
            Assert.That(budget.WaitShare, Is.EqualTo(0.5f));
            Assert.That(budget.JobPace, Is.EqualTo(WGWorldBudgetSystem.SlowPace));
        });

        // A share that isn't one shortens nothing, and no wait is cut to nothing.
        foreach (var (share, left) in new[] { (float.NaN, 1f), (0f, 1f), (-1f, 1f), (2f, 1f), (0.01f, WGWorldBudgetSystem.LeastShare) })
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGWorldBudgetCVars.WaitShare, share));
            Assert.That(budget.WaitShare, Is.EqualTo(left), $"With a share of {share}.");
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
