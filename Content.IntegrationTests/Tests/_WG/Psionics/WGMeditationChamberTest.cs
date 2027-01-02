using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Perception;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Medical;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.SSDIndicator;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The isolation chamber as a bed: straps and canopy apart, who is sealed in, and every way back out.</summary>
[TestFixture]
public sealed class WGMeditationChamberTest
{
    [Test]
    public async Task StrapsAndCanopyAreSeparate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var chambers = server.System<WGMeditationChamberSystem>();
        var fields = server.System<WGFieldPerceptionSystem>();
        var buckles = server.System<SharedBuckleSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var second = (int) server.Timing.TickRate;
        EntityUid esper = default, medic = default, bed = default, tool = default;
        WGMeditationChamberComponent chamber = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            bed = em.SpawnAttachedTo("WGMeditationChamber", at);
            chamber = em.GetComponent<WGMeditationChamberComponent>(bed);
            tool = em.SpawnAttachedTo("Crowbar", at);
            esper = em.SpawnAttachedTo("MobHuman", at);
            medic = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 1.4f, 0.5f));
            server.System<WGPsionicsSystem>().MakePsion(esper, 1, "WGPsionicKinesis");
            Assert.That(buckles.TryBuckle(esper, esper, bed));
            Assert.That(blocker.CanInteract(medic, esper), "Nobody can treat somebody in an open bed.");
        });
        await pair.RunTicksSync(second);

        // Someone is working on them, so the canopy stays up until they stop.
        await server.WaitAssertion(() =>
        {
            var doing = server.System<SharedDoAfterSystem>();
            Assert.That(doing.TryStartDoAfter(new DoAfterArgs(em, medic, 30f, new HealingDoAfterEvent(), medic, esper), out var work));
            Assert.That(chambers.SetCanopy((bed, chamber), true, medic), Is.False, "The canopy came down on a medic's hands.");
            doing.Cancel(work);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(chambers.SetCanopy((bed, chamber), true, medic));
            Assert.That(chambers.SealedIn(esper)?.Owner, Is.EqualTo(bed));
            Assert.That(chambers.Occupant(bed), Is.EqualTo(esper));
            Assert.That(em.GetComponent<TransformComponent>(tool).ParentUid, Is.EqualTo(map.Grid.Owner), "The bed swallowed a crowbar.");
            Assert.That(blocker.CanInteract(medic, esper), Is.False);
            Assert.That(blocker.CanAttack(medic, esper), Is.False);
            Assert.That(blocker.CanInteract(esper, tool), Is.False);
            Assert.That(blocker.CanInteract(esper, bed), "The occupant can't reach their own canopy.");
            Assert.That(em.GetComponent<PhysicsComponent>(esper).CanCollide, Is.False);

            // Powers that take a whole area miss them, and nothing that had hold of them keeps it.
            var spot = server.System<TransformSystem>().GetMapCoordinates(esper);
            Assert.That(server.System<WGPsionicSeveranceSystem>().SeverAround(spot, 0.4f, 5f), Is.Zero);
            Assert.That(server.System<WGPsionicKinesisSystem>().CanKeep(esper), Is.False);

            // What comes from outside stops at the shell; what is already in the body goes on.
            var hurt = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
            var harm = server.System<DamageableSystem>();
            var before = em.GetComponent<DamageableComponent>(esper).TotalDamage;
            harm.TryChangeDamage(esper, hurt, true, origin: medic);
            Assert.That(em.GetComponent<DamageableComponent>(esper).TotalDamage, Is.EqualTo(before));
            harm.TryChangeDamage(esper, hurt, true);
            Assert.That(em.GetComponent<DamageableComponent>(esper).TotalDamage, Is.GreaterThan(before));
        });
        await pair.RunTicksSync(second);

        // Undoing the straps lifts the canopy first and leaves them done up.
        await server.WaitAssertion(() =>
        {
            Assert.That(fields.Shelter(esper), Is.GreaterThan(0f));
            Assert.That(buckles.TryUnbuckle(esper, medic), Is.False);
            Assert.That(chamber.Closed, Is.False);
            Assert.That(em.GetComponent<BuckleComponent>(esper).BuckledTo, Is.EqualTo(bed), "Lifting the canopy let them out of the straps.");
            Assert.That(fields.Shelter(esper), Is.Zero);
            Assert.That(em.HasComponent<WGChamberOccupantComponent>(esper), Is.False);
            Assert.That(em.GetComponent<PhysicsComponent>(esper).CanCollide);
            Assert.That(blocker.CanInteract(medic, esper));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(buckles.TryUnbuckle(esper, medic));
            Assert.That(chambers.Occupant(bed), Is.Null);
            Assert.That(chambers.SetCanopy((bed, chamber), true, medic));
            Assert.That(buckles.TryBuckle(esper, esper, bed), Is.False, "Somebody lay down through the canopy.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryWayOutWorks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var chambers = server.System<WGMeditationChamberSystem>();
        var fields = server.System<WGFieldPerceptionSystem>();
        var buckles = server.System<SharedBuckleSystem>();
        var xforms = server.System<TransformSystem>();
        var second = (int) server.Timing.TickRate;
        EntityUid first = default, other = default, left = default, right = default;
        WGMeditationChamberComponent leftBed = default!, rightBed = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            left = em.SpawnAttachedTo("WGMeditationChamber", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            right = em.SpawnAttachedTo("WGMeditationChamber", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            leftBed = em.GetComponent<WGMeditationChamberComponent>(left);
            rightBed = em.GetComponent<WGMeditationChamberComponent>(right);
            first = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            other = em.SpawnAttachedTo("MobMoth", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            foreach (var esper in new[] { first, other })
                server.System<WGPsionicsSystem>().MakePsion(esper, 1, "WGPsionicKinesis");
            foreach (var bed in new[] { left, right })
                server.System<PowerReceiverSystem>().SetNeedsPower(bed, false);
            Assert.That(buckles.TryBuckle(first, first, left));
            Assert.That(buckles.TryBuckle(other, other, right));
            Assert.That(buckles.TryBuckle(first, first, right), Is.False, "Two in one bed.");
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            if (!em.GetComponent<BuckleComponent>(first).Buckled)
                Assert.That(buckles.TryBuckle(first, first, left));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(chambers.SetCanopy((left, leftBed), true, first));
            Assert.That(chambers.SetCanopy((right, rightBed), true, other));
        });
        await pair.RunTicksSync(second);

        // Opening one bed leaves the other alone, and pushing against the canopy is enough to open it.
        await server.WaitAssertion(() =>
        {
            Assert.That(fields.Isolated(first) && fields.Isolated(other));
            var mover = em.GetComponent<InputMoverComponent>(first);
            mover.HeldMoveButtons = MoveButtons.Up;
            var push = new MoveInputEvent((first, mover), MoveButtons.None);
            em.EventBus.RaiseLocalEvent(first, ref push);
            mover.HeldMoveButtons = MoveButtons.None;
            Assert.That(leftBed.Closed, Is.False, "Pushing didn't open the canopy.");
            Assert.That(fields.Isolated(first), Is.False);
            Assert.That(fields.Isolated(other), "Opening one bed opened the other.");
        });
        await pair.RunTicksSync(second);

        // The shell holds without power, the silence doesn't, and the canopy still lifts.
        await server.WaitAssertion(() =>
        {
            server.System<PowerReceiverSystem>().SetNeedsPower(right, true);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(fields.Shelter(other), Is.GreaterThan(0f));
            Assert.That(fields.Isolated(other), Is.False);
            Assert.That(chambers.SetCanopy((right, rightBed), false, first), "No power, no way out.");
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(chambers.SetCanopy((right, rightBed), true, first));
            Assert.That(chambers.SealedIn(other), Is.Not.Null);

            // Taken out by something that asks nobody.
            xforms.SetCoordinates(other, new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            Assert.That(chambers.SealedIn(other), Is.Null);
            Assert.That(em.HasComponent<WGChamberOccupantComponent>(other), Is.False);
            Assert.That(em.GetComponent<PhysicsComponent>(other).CanCollide);
            Assert.That(chambers.Occupant(right), Is.Null);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            // The shell gives way with somebody in it.
            Assert.That(chambers.SetCanopy((left, leftBed), true, first));
            Assert.That(chambers.SealedIn(first), Is.Not.Null);
            em.DeleteEntity(left);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(first), "The bed took its occupant with it.");
            Assert.That(em.HasComponent<WGChamberOccupantComponent>(first), Is.False);
            Assert.That(em.GetComponent<PhysicsComponent>(first).CanCollide);
            Assert.That(em.GetComponent<BuckleComponent>(first).Buckled, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A patient whose player drops out stays a patient, can be let out by anyone, and comes back to a canopy that opens.</summary>
    [Test]
    public async Task ALostConnectionShutsNobodyIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var chambers = server.System<WGMeditationChamberSystem>();
        var monitors = server.System<WGPatientMonitorSystem>();
        var net = client.ResolveDependency<IClientNetManager>();
        var second = (int) server.Timing.TickRate;
        var name = pair.Player!.Name;
        EntityUid esper = default, medic = default, bed = default;
        WGMeditationChamberComponent chamber = default!;
        Entity<WGPatientMonitorComponent> monitor = default;
        var session = 0;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            bed = em.SpawnAttachedTo("WGMeditationChamber", at);
            chamber = em.GetComponent<WGMeditationChamberComponent>(bed);
            var screen = em.SpawnAttachedTo("WGEsperPatientMonitor", at);
            monitor = (screen, em.GetComponent<WGPatientMonitorComponent>(screen));
            foreach (var machine in new[] { bed, screen })
                server.System<PowerReceiverSystem>().SetNeedsPower(machine, false);

            esper = em.SpawnAttachedTo("MobHuman", at);
            medic = em.SpawnAttachedTo("MobHuman", at);
            server.System<WGPsionicsSystem>().MakePsion(esper, 1, "WGPsionicKinesis");
            Assert.That(server.PlayerMan.SetAttachedEntity(pair.Player, esper));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(esper, esper, bed));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            // The monitor stands right against them.
            Assert.That(em.GetComponent<BuckleComponent>(esper).BuckledTo, Is.EqualTo(bed), "A monitor knocked the patient out of the straps.");
            Assert.That(chambers.SetCanopy((bed, chamber), true, esper));
        });
        await pair.RunTicksSync((int) (monitor.Comp.Settle.TotalSeconds * second) + second);
        await server.WaitAssertion(() =>
        {
            Assert.That(monitors.Read(monitor).Scan, Is.EqualTo(WGPatientScan.Read));
            session = monitor.Comp.Session;
        });

        await client.WaitPost(() => net.ClientDisconnect("For testing"));
        await pair.RunTicksSync(second * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.PlayerMan.PlayerCount, Is.Zero);
            Assert.That(em.GetComponent<SSDIndicatorComponent>(esper).IsSSD);
            Assert.That(chambers.SealedIn(esper)?.Owner, Is.EqualTo(bed), "The bed let go of somebody who only lost their connection.");

            var alone = monitors.Read(monitor);
            Assert.That(alone.Session, Is.EqualTo(session), "The monitor took a lost connection for a new patient.");
            Assert.That(alone.Scan, Is.EqualTo(WGPatientScan.Read));
            Assert.That(alone.Vitals, Is.Not.Null);

            Assert.That(chambers.SetCanopy((bed, chamber), false, medic), "Nobody could let them out.");
            Assert.That(server.System<ActionBlockerSystem>().CanInteract(medic, esper));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() => Assert.That(chambers.SetCanopy((bed, chamber), true, medic)));

        client.SetConnectTarget(server);
        await client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await pair.RunTicksSync(second);

        // The test server keeps no round to rejoin, so they are put back in their body by hand.
        await server.WaitAssertion(() =>
        {
            Assert.That(server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(), esper));
            Assert.That(em.GetComponent<SSDIndicatorComponent>(esper).IsSSD, Is.False);
            Assert.That(chambers.SealedIn(esper)?.Owner, Is.EqualTo(bed));
        });
        await pair.RunTicksSync(second);

        // Their own client has to know it too, or it would let them walk about under the glass.
        await client.WaitAssertion(() =>
        {
            var self = client.PlayerMan.LocalEntity!.Value;
            Assert.That(client.EntMan.GetEntity(em.GetNetEntity(esper)), Is.EqualTo(self));
            Assert.That(client.EntMan.GetComponent<WGChamberOccupantComponent>(self).Chamber, Is.EqualTo(client.EntMan.GetEntity(em.GetNetEntity(bed))));
            Assert.That(client.System<SharedWGMeditationChamberSystem>().SealedIn(self), Is.Not.Null);
        });

        await server.WaitAssertion(() =>
        {
            var mover = em.GetComponent<InputMoverComponent>(esper);
            mover.HeldMoveButtons = MoveButtons.Up;
            var push = new MoveInputEvent((esper, mover), MoveButtons.None);
            em.EventBus.RaiseLocalEvent(esper, ref push);
            mover.HeldMoveButtons = MoveButtons.None;
            Assert.That(chamber.Closed, Is.False, "They came back and couldn't get out.");
            Assert.That(em.HasComponent<WGChamberOccupantComponent>(esper), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheAirInsideIsFitToBreathe()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var chambers = server.System<WGMeditationChamberSystem>();
        var air = server.System<AtmosphereSystem>();
        var second = (int) server.Timing.TickRate;
        EntityUid esper = default, bed = default;
        WGMeditationChamberComponent chamber = default!;

        GasMixture Breath()
        {
            var ev = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(esper, ref ev);
            return ev.Gas;
        }

        await server.WaitAssertion(() =>
        {
            air.SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            bed = em.SpawnAttachedTo("WGMeditationChamber", at);
            chamber = em.GetComponent<WGMeditationChamberComponent>(bed);
            esper = em.SpawnAttachedTo("MobHuman", at);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(esper, esper, bed));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(chambers.SetCanopy((bed, chamber), true, esper));
            Assert.That(Breath(), Is.Null, "A dark dock in a good room should let the room in.");

            // The room goes to vacuum: without power they are on what the canopy closed on.
            air.SetMapAtmosphere(map.MapUid, true, GasMixture.SpaceGas);
            Assert.That(chamber.Air.TotalMoles, Is.GreaterThan(0f), "The canopy closed on nothing.");
            Assert.That(Breath(), Is.SameAs(chamber.Air));
            Assert.That(air.GetContainingMixture(esper)?.Pressure, Is.GreaterThan(80f), "The vacuum got in.");
            server.System<PowerReceiverSystem>().SetNeedsPower(bed, false);
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            var fed = Breath();
            Assert.That(fed, Is.Not.Null);
            Assert.That(fed!.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(1f));
            Assert.That(chambers.SetCanopy((bed, chamber), false, esper));
            Assert.That(Breath(), Is.Null);
        });
        await pair.CleanReturnAsync();
    }
}
