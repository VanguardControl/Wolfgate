#nullable enable
using System.Linq;
using System.Reflection;
using Content.Server._WG.TickSchedule;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._WG.Performance;
using Content.Shared.Morgue.Components;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.TickSchedule;

/// <summary>Checks the systems that update every few ticks are ones that can, and that they lose no time by it.</summary>
[TestFixture]
[TestOf(typeof(WGTickScheduleSystem))]
public sealed class TickScheduleTest
{
    /// <summary>Ten seconds. Every interval divides it.</summary>
    private const int Ticks = 304;

    [Test]
    public void ListedSystemsMayWait()
    {
        Type[] serverOnly = [typeof(WGTickSchedule), typeof(TickScheduleSystem)];
        var assemblies = serverOnly.Select(type => type.Assembly).ToArray();

        Assert.That(WGTickSchedule.Systems.Select(entry => entry.System), Is.Unique, "A system is listed twice.");
        Assert.Multiple(() =>
        {
            foreach (var (system, ticks) in WGTickSchedule.Systems)
            {
                Assert.That(assemblies, Does.Contain(system.Assembly), $"{system.Name} also runs on the client, which would update it every tick.");
                Assert.That(new[] { 2, 4, 8 }, Does.Contain(ticks), $"{system.Name}: with any other interval a one-second timer takes over 32 ticks.");
                Assert.That(Buckets(system), Is.Empty, $"{system.Name} files entities by tick, so it would miss those of the ticks it skips.");
            }
        });
    }

    [Test]
    public async Task IntervalsReachTheEngine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var schedule = server.System<TickScheduleSystem>();
        Assert.Multiple(() =>
        {
            foreach (var (system, ticks) in WGTickSchedule.Systems)
            {
                Assert.That(server.EntMan.EntitySysManager.TryGetEntitySystem(system, out _), $"{system.Name} doesn't run.");
                Assert.That(schedule.GetInterval(system), Is.EqualTo(ticks), $"The engine has another interval for {system.Name}.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Three systems that add up time get as far on the schedule as off it.</summary>
    [Test]
    public async Task TimeAddsUpTheSame()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var schedule = server.System<TickScheduleSystem>();
        var map = await pair.CreateTestMap();

        ExpendableLightComponent torch = default!;
        MorgueComponent morgue = default!;
        PowerChargeComponent generator = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(schedule.Enabled, Is.False, "The schedule is on without anyone having turned it on.");

            var lit = entMan.SpawnAttachedTo("Torch", map.GridCoords);
            torch = entMan.GetComponent<ExpendableLightComponent>(lit);
            Assert.That(server.System<ExpendableLightSystem>().TryActivate((lit, torch)), "The torch doesn't light.");

            morgue = entMan.GetComponent<MorgueComponent>(entMan.SpawnAttachedTo("Morgue", map.GridCoords));
            morgue.BeepTime = 1000f; // it starts again from nothing at each beep

            // With no power it loses charge.
            generator = entMan.GetComponent<PowerChargeComponent>(entMan.SpawnAttachedTo("GravityGeneratorMini", map.GridCoords));
        });

        var off = await Run(false);
        var on = await Run(true);
        Assert.Multiple(() =>
        {
            Assert.That(off.TorchSteps, Is.EqualTo(Ticks + 1), "Off the schedule the torch burns down every tick.");
            Assert.That(on.TorchSteps, Is.InRange(Ticks / 4, Ticks / 4 + 2), "On the schedule it burns down every 4th tick.");
            Assert.That(off.Burnt, Is.EqualTo(Seconds(Ticks + 1)).Within(0.01), "The torch's time is off.");
            Assert.That(on.Burnt, Is.EqualTo(off.Burnt).Within(0.01), "The torch lost time.");
            Assert.That(on.Counted, Is.EqualTo(off.Counted).Within(0.01), "The morgue lost time.");
            Assert.That(off.Discharged, Is.GreaterThan(0), "The generator kept its charge.");
            Assert.That(on.Discharged, Is.EqualTo(off.Discharged).Within(0.001), "The generator lost time.");
        });

        await pair.CleanReturnAsync();
        return;

        double Seconds(int ticks) => ticks * server.ResolveDependency<IGameTiming>().TickPeriod.TotalSeconds;

        // The tick after the schedule goes off brings each system whatever it is still owed.
        async Task<(double Burnt, double Counted, double Discharged, int TorchSteps)> Run(bool scheduled)
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.SysSystemSchedule, scheduled));
            var (burning, counting, charge) = (torch.StateExpiryTime, morgue.AccumulatedFrameTime, generator.Charge);
            var steps = 0;
            for (var tick = 0; tick <= Ticks; tick++)
            {
                if (tick == Ticks)
                    await server.WaitPost(() => server.CfgMan.SetCVar(CVars.SysSystemSchedule, false));

                var before = torch.StateExpiryTime;
                await server.WaitRunTicks(1);
                if (torch.StateExpiryTime < before)
                    steps++;
            }

            return (burning - torch.StateExpiryTime, morgue.AccumulatedFrameTime - counting, charge - generator.Charge, steps);
        }
    }

    private static FieldInfo[] Buckets(Type system)
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var fields = Enumerable.Empty<FieldInfo>();
        for (var type = system; type != null; type = type.BaseType)
        {
            fields = fields.Concat(type.GetFields(declared));
        }

        return fields.Where(field => field.FieldType == typeof(WGTickBuckets)).ToArray();
    }
}
