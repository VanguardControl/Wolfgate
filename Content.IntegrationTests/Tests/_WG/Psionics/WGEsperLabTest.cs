using System.Linq;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Power.Components;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Disk;
using Content.Server.Storage.Components;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Buckle;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The lab's machines: chamber rules, scanner records, the fork's bands and the superposition cradles.</summary>
[TestFixture]
public sealed class WGEsperLabTest
{
    [Test]
    public async Task SenseFollowsTheLoadOnAnOrdinaryDeck()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var powers = server.System<WGPsionicsSystem>();
        var fields = server.System<WGFieldPerceptionSystem>();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid user = default, emitter = default, battery = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            for (var x = -3; x <= 3; x++)
            for (var y = -1; y <= 1; y++)
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            user = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            powers.MakePsion(user, 1, "WGPsionicHush");
            emitter = em.SpawnAttachedTo("Emitter", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            battery = em.SpawnAttachedTo("SMESBasic", new EntityCoordinates(map.Grid, -1.5f, 0.5f));
            server.System<WGPsionicUndertowSystem>().ToggleLook(user);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var look = em.GetComponent<WGPsionicLookingComponent>(user);
            WGFieldSample Scan() => fields.Read(user, map.MapUid, xforms.GetMapCoordinates(user), look)!;
            var load = em.GetComponent<PowerConsumerComponent>(emitter).NetworkLoad;
            var store = em.GetComponent<PowerNetworkBatteryComponent>(battery);
            store.Enabled = true;
            store.CurrentReceiving = 120_000;
            load.Enabled = true;
            load.ReceivingPower = 2_000;
            var first = Scan();
            WGFieldContact Find(WGFieldSample sample, EntityUid id) => sample.Contacts.Single(m => m.Target == em.GetNetEntity(id));
            Assert.That(Find(first, emitter).Strength, Is.EqualTo(3));
            Assert.That(Find(first, battery).Strength, Is.EqualTo(5));
            Assert.That(first.Contacts.All(c => (c.Bands & WGFieldBand.Magnetic) == 0));
            load.ReceivingPower = 20_000;
            Assert.That(Find(Scan(), emitter).Strength, Is.EqualTo(4));
            load.ReceivingPower = 0;
            Assert.That(Scan().Contacts.Any(c => c.Target == em.GetNetEntity(emitter) && c.Strength > 0), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFullFieldKeepsTheMagneticCoilAndDistantSupply()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid user = default, coil = default, supply = default;
        EntityCoordinates At(int x, int y) => new(map.Grid, x + 0.5f, y + 0.5f);
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var tiles = server.System<SharedMapSystem>();
            for (var x = -5; x <= 5; x++)
            for (var y = -2; y <= 2; y++)
                tiles.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            user = em.SpawnAttachedTo("MobHuman", At(0, 0));
            server.System<WGPsionicsSystem>().MakePsion(user, 1, "WGPsionicHush");
            server.System<WGPsionicUndertowSystem>().ToggleLook(user);
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
            {
                if (x != 0 || y != 0)
                    em.SpawnAttachedTo("WGEsperLabTerminal", At(x, y));
            }

            coil = em.SpawnAttachedTo("WGFieldCalibrationCoil", At(3, 0));
            server.System<PowerReceiverSystem>().SetNeedsPower(coil, false);
            supply = em.SpawnAttachedTo("SolarPanel", At(-5, 0));
        });

        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var generator = em.GetComponent<PowerSupplierComponent>(supply);
            generator.Enabled = true;
            generator.NetworkSupply.CurrentSupply = 120_000;
            var contacts = server.System<WGFieldPerceptionSystem>().Read(user, map.MapUid,
                server.System<SharedTransformSystem>().GetMapCoordinates(user),
                em.GetComponent<WGPsionicLookingComponent>(user))!.Contacts;
            Assert.That(contacts.Count, Is.EqualTo(WGPerception.ContactLimit));
            Assert.That(contacts[0].Target, Is.EqualTo(em.GetNetEntity(coil)));
            Assert.That(contacts[0].Strength, Is.EqualTo(2));
            Assert.That(contacts[1].Target, Is.EqualTo(em.GetNetEntity(supply)));
            Assert.That(contacts[1].Strength, Is.EqualTo(5));
            Assert.That(contacts.Skip(2).All(m => m.Strength == 1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChamberBlocksCastingAndOnlySilencesWhenPowered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var fields = server.System<WGFieldPerceptionSystem>();
        EntityUid user = default, chamber = default;
        await server.WaitAssertion(() =>
        {
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            user = entities.SpawnAttachedTo("MobHuman", at);
            chamber = entities.SpawnAttachedTo("WGMeditationChamber", at);
            psionics.MakePsion(user, 1, "WGPsionicKinesis");
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(user, user, chamber));
            server.System<PowerReceiverSystem>().SetNeedsPower(chamber, false);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(fields.Shelter(user), Is.Zero, "An open canopy sheltered somebody.");
            var bed = entities.GetComponent<WGMeditationChamberComponent>(chamber);
            Assert.That(server.System<WGMeditationChamberSystem>().SetCanopy((chamber, bed), true, user));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var power = server.ProtoMan.Index<Content.Shared._WG.Psionics.WGPsionicPowerPrototype>("WGPsionicGrip");
            var attempt = new WGPsionicCastAttemptEvent(user, power, null);
            entities.EventBus.RaiseLocalEvent(user, ref attempt, true);
            Assert.That(attempt.Cancelled, "A psion cast from inside a closed chamber.");
            Assert.That(fields.Shelter(user), Is.GreaterThan(0f));
            Assert.That(fields.Isolated(user), "A powered chamber let the noise in.");

            // Start the measurement after the receiver has reported its power state.
            var subject = entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user);
            subject.Strain = 3;
            subject.BurnoutRemaining = 60f;
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var subject = entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user);
            Assert.That(subject.BurnoutRemaining, Is.EqualTo(58f).Within(0.2f));
            server.System<PowerReceiverSystem>().SetNeedsPower(chamber, true);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(fields.Shelter(user), Is.GreaterThan(0f), "An unpowered chamber lost its Drift shelter.");
            Assert.That(fields.Isolated(user), Is.False, "An unpowered chamber still shut out the noise.");
            var subject = entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user);
            subject.BurnoutRemaining = 58f;
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var subject = entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user);
            Assert.That(subject.BurnoutRemaining, Is.EqualTo(57f).Within(0.2f));
            entities.DeleteEntity(chamber);
            entities.DeleteEntity(user);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScannerPrintsOneRecordPerStillSession()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid user = default, chair = default;
        await server.WaitAssertion(() =>
        {
            // Air, so nothing hurts the subject out of their stillness.
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            chair = entities.SpawnAttachedTo("WGEsperMindScanner", at);
            user = entities.SpawnAttachedTo("MobHuman", at);
            psionics.MakePsion(user, 4, "WGPsionicKinesis");
            entities.GetComponent<WGMindScannerComponent>(chair).Session = 2f;
            server.System<PowerReceiverSystem>().SetNeedsPower(chair, false);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(user, user, chair));
        });
        // Sit first, then settle: buckling moves the body onto the seat.
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(psionics.BeginStill((user, entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user))));
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 4f));
        await server.WaitAssertion(() =>
        {
            var records = entities.EntityQuery<ResearchDiskComponent>().ToList();
            Assert.That(records, Has.Count.EqualTo(1), "One still session should print exactly one record.");
            var psion = entities.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(user);
            var expected = WGMindScannerSystem.Points(entities.GetComponent<WGMindScannerComponent>(chair), psion.PrimaryDepth);
            Assert.That(records[0].Points, Is.EqualTo(expected));
            Assert.That(expected, Is.GreaterThan(1500), "A strong Esper's record should be worth more than the base.");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 4f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityQuery<ResearchDiskComponent>().Count(), Is.EqualTo(1), "The cooldown let a second record through.");
            var disks = entities.EntityQueryEnumerator<ResearchDiskComponent>();
            while (disks.MoveNext(out var disk, out _))
                entities.DeleteEntity(disk);
            entities.DeleteEntity(user);
            entities.DeleteEntity(chair);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHandlerStartsAnotherScanSoonerAndItBurns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var scans = server.System<WGMindScannerSystem>();
        var tick = (int) server.Timing.TickRate;
        EntityUid user = default, chair = default, handler = default;
        WGPsionComponent psion = default!;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            server.CfgMan.SetCVar(WGPsionicsCVars.ScanAgain, 3f);
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            chair = entities.SpawnAttachedTo("WGEsperMindScanner", at);
            user = entities.SpawnAttachedTo("MobHuman", at);
            handler = entities.SpawnAttachedTo("MobHuman", at);
            psion = psionics.MakePsion(user, 6, "WGPsionicKinesis").Value.Comp;
            entities.GetComponent<WGMindScannerComponent>(chair).Session = 2f;
            server.System<PowerReceiverSystem>().SetNeedsPower(chair, false);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(user, user, chair));
        });
        await pair.RunTicksSync(tick);
        await server.WaitAssertion(() =>
        {
            var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var hands = server.System<SharedHandsSystem>();
            Assert.That(Again(), Is.False, "somebody with no ID card ran the scanner.");
            var card = entities.SpawnAttachedTo("WGAsfMedicIDCard", at);
            Assert.That(hands.TryPickupAnyHand(handler, card));
            Assert.That(Again(), Is.False, "a Medic ran the scanner on their ASF access alone.");
            entities.DeleteEntity(card);
            Assert.That(hands.TryPickupAnyHand(handler, entities.SpawnAttachedTo("WGAsfHandlerIDCard", at)));
            Assert.That(Again(), Is.False, "an Esper who was never scanned has nothing to be rushed through.");
            Assert.That(psionics.BeginStill((user, psion)));
        });
        await Until(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.Strain, Is.Zero, "a first scan burnt them.");
            Assert.That(Again(), Is.False, "the halo was still cooling.");
        });
        await pair.RunTicksSync(tick * 4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Records(), Is.EqualTo(1), "another scan started by itself.");
            Assert.That(Again(), "a Handler couldn't start another.");
        });
        await Until(2);
        await server.WaitAssertion(() => Assert.That(psion.Strain, Is.EqualTo(1), "a second scan so soon didn't burn."));

        // The third grade is as far as anybody can push them.
        await server.WaitPost(() => psionics.Burn((user, psion), 2));
        await pair.RunTicksSync(tick * 4);
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.Strain, Is.EqualTo(3));
            Assert.That(Again(), Is.False, "they were scanned with nothing left to give.");
        });
        await pair.CleanReturnAsync();
        return;

        bool Again() => scans.Again((chair, entities.GetComponent<WGMindScannerComponent>(chair)), handler);

        int Records() => entities.EntityQuery<ResearchDiskComponent>().Count();

        async Task Until(int records)
        {
            for (var i = 0; i < 8; i++)
            {
                await pair.RunTicksSync(tick);
                var found = 0;
                await server.WaitPost(() => found = Records());
                if (found >= records)
                    return;
            }

            Assert.Fail($"No record number {records}.");
        }
    }

    [Test]
    public async Task ForkBandsFollowTheDrawThresholds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var lab = server.System<WGEsperLabSystem>();
            Assert.That(lab.Band(0f), Is.EqualTo(0));
            Assert.That(lab.Band(0.05f), Is.EqualTo(1));
            Assert.That(lab.Band(10f), Is.EqualTo(3));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CradlesHoldOneSpecimenUntilObserved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var storage = server.System<SharedEntityStorageSystem>();
        var cradles = server.System<WGSuperpositionCradleSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid a = default, b = default, puck = default, user = default;
        await server.WaitAssertion(() =>
        {
            var mapSystem = server.System<SharedMapSystem>();
            for (var x = 1; x < 4; x++)
                mapSystem.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            a = entities.SpawnAttachedTo("WGEsperSuperpositionCradle", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            b = entities.SpawnAttachedTo("WGEsperSuperpositionCradle", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            user = entities.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            puck = entities.SpawnAttachedTo("WGEsperCalibrationPuck", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            server.System<PowerReceiverSystem>().SetNeedsPower(a, false);
            server.System<PowerReceiverSystem>().SetNeedsPower(b, false);
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(a).Partner, Is.EqualTo(b), "Anchored cradles didn't pair.");
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(b).Partner, Is.EqualTo(a));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            storage.OpenStorage(a);
            entities.System<SharedTransformSystem>().SetCoordinates(puck, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            storage.CloseStorage(a);
            Assert.That(entities.GetComponent<EntityStorageComponent>(a).Contents.Contains(puck), "The cradle didn't take the puck.");
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(a).Superposed, "Sealing one specimen didn't superpose the pair.");
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(b).Superposed);

            // An Esper's Resonance on the far cradle finds it there, for one Hold.
            var psion = psionics.MakePsion(user, 1, "WGPsionicKinesis").Value;
            psionics.SetHolds(psion, 2);
            Assert.That(psionics.TryCast(psion, "WGPsionicResonance", b, null), "Resonance on a superposed cradle failed.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(1));
            Assert.That(entities.GetComponent<EntityStorageComponent>(b).Contents.Contains(puck), "Observation didn't put the puck in the observed cradle.");
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(a).Superposed, Is.False);
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(b).Here, Is.EqualTo(1));

            // Sealed again from b: losing power decoheres it and it stays put.
            storage.OpenStorage(a);
            storage.CloseStorage(a);
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(b).Superposed, "Re-sealing didn't superpose again.");
            server.System<PowerReceiverSystem>().SetNeedsPower(a, true);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGSuperpositionCradleComponent>(b).Superposed, Is.False, "A dead supply didn't decohere the pair.");
            Assert.That(entities.GetComponent<EntityStorageComponent>(b).Contents.Contains(puck), "Decoherence moved the specimen.");
            entities.DeleteEntity(user);
            entities.DeleteEntity(a);
            entities.DeleteEntity(b);
        });
        await pair.CleanReturnAsync();
    }
}
