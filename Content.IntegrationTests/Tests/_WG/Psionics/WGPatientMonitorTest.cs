using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Buckle;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The patient monitor: one bed each, honest about what it can't tell, and no trace of the last patient.</summary>
[TestFixture]
[TestOf(typeof(WGPatientMonitorSystem))]
public sealed class WGPatientMonitorTest
{
    [Test]
    public async Task EachMonitorKeepsToItsOwnBed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var monitors = server.System<WGPatientMonitorSystem>();
        var chambers = server.System<WGMeditationChamberSystem>();
        var xforms = server.System<TransformSystem>();
        EntityUid near = default, far = default, third = default;
        Entity<WGPatientMonitorComponent> one = default, two = default;

        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            near = em.SpawnAttachedTo("WGMeditationChamber", At(map, 0f));
            far = em.SpawnAttachedTo("WGMeditationChamber", At(map, 4f));
            one = Monitor(server, map, 1f);
            two = Monitor(server, map, 2f);
            monitors.Watch(one);
            monitors.Watch(two);
            Assert.That(one.Comp.Bed, Is.EqualTo(near));
            Assert.That(two.Comp.Bed, Is.EqualTo(far), "Two monitors took one bed.");
            Assert.That(monitors.Read(two).Steps, Is.EqualTo(2));
            Assert.That(monitors.Read(two).Way, Is.EqualTo(Direction.East));
            Assert.That(monitors.LinkNext(one));
            Assert.That(one.Comp.Bed, Is.EqualTo(near), "The other bed is spoken for.");

            // A bed that is wheeled off is lost, and the monitor doesn't quietly pick up another patient.
            third = em.SpawnAttachedTo("WGMeditationChamber", At(map, -1f));
            xforms.Unanchor(near);
            xforms.SetCoordinates(near, At(map, 12f));
            monitors.Watch(one);
            Assert.That(one.Comp.Bed, Is.Null);
            Assert.That(monitors.Read(one).Linked, Is.False);
            monitors.Watch(one);
            Assert.That(one.Comp.Bed, Is.Null, "It took a new bed on its own.");
            Assert.That(monitors.LinkNext(one));
            Assert.That(one.Comp.Bed, Is.EqualTo(third));

            // A bed that is gone altogether.
            em.DeleteEntity(far);
            monitors.Watch(two);
            Assert.That(monitors.Read(two).Linked, Is.False);
            Assert.That(chambers.Occupant(third), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AReadingBelongsToOnePatientAndOneSitting()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var monitors = server.System<WGPatientMonitorSystem>();
        var chambers = server.System<WGMeditationChamberSystem>();
        var buckles = server.System<SharedBuckleSystem>();
        var power = server.System<PowerReceiverSystem>();
        var second = (int) server.Timing.TickRate;
        EntityUid esper = default, moth = default, ipc = default, bed = default;
        WGMeditationChamberComponent chamber = default!;
        Entity<WGPatientMonitorComponent> monitor = default;
        var session = 0;

        async Task Canopy(bool closed)
        {
            await pair.RunTicksSync(second);
            await server.WaitAssertion(() => Assert.That(chambers.SetCanopy((bed, chamber), closed, null)));
        }

        async Task Settle()
        {
            await pair.RunTicksSync((int) (monitor.Comp.Settle.TotalSeconds * second) + second);
        }

        async Task Swap(EntityUid from, EntityUid to)
        {
            await Canopy(false);
            await server.WaitAssertion(() =>
            {
                buckles.Unbuckle(from, null);
                Assert.That(buckles.TryBuckle(to, null, bed), "The next patient couldn't lie down.");
            });
            await Canopy(true);
        }

        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            bed = em.SpawnAttachedTo("WGMeditationChamber", At(map, 0f));
            chamber = em.GetComponent<WGMeditationChamberComponent>(bed);
            power.SetNeedsPower(bed, false);
            monitor = Monitor(server, map, 1f);
            esper = em.SpawnAttachedTo("MobHuman", At(map, 0f));
            moth = em.SpawnAttachedTo("MobMoth", At(map, 0f));
            ipc = em.SpawnAttachedTo("MobIPC", At(map, 0f));
            server.System<WGPsionicsSystem>().MakePsion(esper, 6, "WGPsionicKinesis");

            monitors.Watch(monitor);
            var empty = monitors.Read(monitor);
            Assert.That(empty.Linked);
            Assert.That(empty.Patient, Is.Null);
            Assert.That(empty.Vitals, Is.Null);
            Assert.That(empty.Temperature, Is.Null, "It read a temperature off an empty bed.");
            Assert.That(empty.Reading, Is.Null);
            Assert.That(buckles.TryBuckle(esper, null, bed));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            // Strapped in is enough for the pulse; the rest needs the canopy.
            var open = monitors.Read(monitor);
            Assert.That(open.Patient, Is.Not.Null);
            Assert.That(open.Vitals?.State, Is.EqualTo(WolfmedVitalsState.Up));
            Assert.That(open.Vitals!.Blood, Is.GreaterThan(0.9f));
            Assert.That(open.Temperature, Is.EqualTo(310f).Within(5f));
            Assert.That(open.Scan, Is.EqualTo(WGPatientScan.None));
        });
        await Canopy(true);
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            var early = monitors.Read(monitor);
            Assert.That(early.Scan, Is.EqualTo(WGPatientScan.Settling));
            Assert.That(early.Reading, Is.Null, "The reading left before it was ready.");
        });
        await Settle();
        await server.WaitAssertion(() =>
        {
            var reading = monitors.Read(monitor);
            Assert.That(reading.Scan, Is.EqualTo(WGPatientScan.Read));
            Assert.That(reading.Reading, Has.Length.EqualTo(WGPatientReading.Axes));
            Assert.That(reading.Reading![3], Is.GreaterThanOrEqualTo(3), "Kinesis is the fourth corner.");
            Assert.That(reading.Reading.Max(), Is.EqualTo(reading.Reading[3]));
            session = reading.Session;

            // Burnt out, the same mind is harder to make out.
            var psion = em.GetComponent<WGPsionComponent>(esper);
            psion.BurnoutRemaining = 60f;
            Assert.That(monitors.Read(monitor).Reading![3], Is.LessThanOrEqualTo(3));
            psion.BurnoutRemaining = 0f;

            // The bed goes dark: the picture goes with it, the pulse doesn't.
            power.SetNeedsPower(bed, true);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            var dark = monitors.Read(monitor);
            Assert.That(dark.Scan, Is.EqualTo(WGPatientScan.None));
            Assert.That(dark.Reading, Is.Null, "The last reading outlived the power.");
            Assert.That(dark.Session, Is.GreaterThan(session));
            Assert.That(dark.Vitals, Is.Not.Null);
            power.SetNeedsPower(bed, false);
        });
        await Settle();
        await server.WaitAssertion(() => Assert.That(monitors.Read(monitor).Scan, Is.EqualTo(WGPatientScan.Read)));

        // A quick swap: the next patient never wears the last one's reading.
        session = monitor.Comp.Session;
        await Swap(esper, moth);
        await pair.RunTicksSync(second / 2);
        await server.WaitAssertion(() =>
        {
            var next = monitors.Read(monitor);
            Assert.That(next.Session, Is.GreaterThan(session));
            Assert.That(next.Reading, Is.Null);
        });
        await Settle();
        await server.WaitAssertion(() =>
        {
            Assert.That(monitors.Read(monitor).Reading, Is.All.EqualTo(WGPatientReading.Flat), "Nobody in particular should read flat.");
        });

        // A chassis has machine signs and reads as flat as anyone.
        await Swap(moth, ipc);
        await Settle();
        await server.WaitAssertion(() =>
        {
            var machine = monitors.Read(monitor);
            Assert.That(machine.Vitals?.Mechanical, Is.True);
            Assert.That(machine.Reading, Is.All.EqualTo(WGPatientReading.Flat));
        });

        // The dead have signs, of a sort, and no reading.
        await Swap(ipc, moth);
        await server.WaitAssertion(() => server.System<MobStateSystem>().ChangeMobState(moth, MobState.Dead));
        await Settle();
        await server.WaitAssertion(() =>
        {
            var dead = monitors.Read(monitor);
            Assert.That(dead.Patient, Is.Not.Null);
            Assert.That(dead.Scan, Is.EqualTo(WGPatientScan.None));

            // Losing the monitor shuts nobody in.
            power.SetNeedsPower(monitor, true);
        });
        await Canopy(false);
        await server.WaitAssertion(() =>
        {
            Assert.That(chamber.Closed, Is.False);
            em.DeleteEntity(monitor);
            Assert.That(chambers.Occupant(bed), Is.EqualTo(moth));
        });
        await pair.CleanReturnAsync();
    }

    private static Entity<WGPatientMonitorComponent> Monitor(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, float x)
    {
        var uid = server.EntMan.SpawnAttachedTo("WGEsperPatientMonitor", At(map, x));
        server.System<PowerReceiverSystem>().SetNeedsPower(uid, false);
        return (uid, server.EntMan.GetComponent<WGPatientMonitorComponent>(uid));
    }

    private static void Floor(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map)
    {
        server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
        for (var x = -3; x <= 14; x++)
            server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
    }

    private static EntityCoordinates At(TestMapData map, float x)
    {
        return new EntityCoordinates(map.Grid, 0.5f + x, 0.5f);
    }
}
