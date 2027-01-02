using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The lab control console, the interference it runs, its plates and trials, and the lab's cat.</summary>
[TestFixture]
[TestOf(typeof(WGEsperLabControlSystem))]
public sealed class WGEsperLabControlTest
{
    [Test]
    public async Task InterferenceCostsMoreThenLessWorksThenNothingDoes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var interference = server.System<WGEsperInterferenceSystem>();
        EntityUid generator = default, esper = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            generator = Put(server, map, "WGEsperInterference", 0, 0);
            esper = Put(server, map, "MobHuman", 3, 0);
            psionics.MakePsion(esper, 6, "WGPsionicKinesis", "WGPsionicEcho");
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() =>
        {
            var ent = (generator, server.EntMan.GetComponent<WGEsperInterferenceComponent>(generator));

            (bool Refused, int Extra, bool NoBorrow) Try(string power)
            {
                var attempt = new WGPsionicCastAttemptEvent(esper, server.ProtoMan.Index<WGPsionicPowerPrototype>(power), null);
                server.EntMan.EventBus.RaiseLocalEvent(esper, ref attempt, true);
                return (attempt.Cancelled, attempt.ExtraCost, attempt.NoBorrow);
            }

            Assert.That(Try("WGPsionicGrip"), Is.EqualTo((false, 0, false)), "A generator that is off did something.");
            interference.SetLevel(ent, WGEsperInterferenceLevel.Dampen);
            Assert.That(Try("WGPsionicGrip"), Is.EqualTo((false, 1, false)));
            interference.SetLevel(ent, WGEsperInterferenceLevel.Suppress);
            Assert.That(Try("WGPsionicGrip"), Is.EqualTo((false, 0, true)));
            Assert.That(Try("WGPsionicCrush").Refused, "Suppress let a deep power through.");
            Assert.That(Try("WGPsionicTempest").Refused, "Suppress let a Keystone through.");
            interference.SetLevel(ent, WGEsperInterferenceLevel.Silence);
            Assert.That(Try("WGPsionicGrip").Refused, "Silence let a power through.");
            Assert.That(Try("WGPsionicBeStill").Refused, Is.False, "Silence took stillness away.");
            Assert.That(psionics.Listen(esper).Multiplier, Is.LessThan(1f), "Interference should slow drawing.");

            Put(server, map, "WGEsperLabWindow", 1, 0);
            Assert.That(interference.At(esper, out _), Is.EqualTo(WGEsperInterferenceLevel.Silence), "Glass should not stop it.");
            Put(server, map, "WallSolid", 2, 0);
            Assert.That(interference.At(esper, out _), Is.EqualTo(WGEsperInterferenceLevel.Off), "A wall should stop it.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SuppressionShowsOnTheForkAndToTheEsper()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid generator = default, esper = default, handler = default, fork = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            generator = Put(server, map, "WGEsperInterference", 0, 0);
            esper = Put(server, map, "MobHuman", 3, 0);
            handler = Put(server, map, "MobHuman", 3, 1);
            fork = Put(server, map, "WGEsperSurveyFork", 3, 1);
            server.System<WGPsionicsSystem>().MakePsion(esper, 3, "WGPsionicKinesis");
            Assert.That(server.System<SharedHandsSystem>().TryPickup(handler, fork, checkActionBlocker: false, animate: false));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        foreach (var level in new[] { WGEsperInterferenceLevel.Suppress, WGEsperInterferenceLevel.Off })
        {
            await server.WaitAssertion(() =>
                server.System<WGEsperInterferenceSystem>().SetLevel((generator, server.EntMan.GetComponent<WGEsperInterferenceComponent>(generator)), level));
            await pair.RunTicksSync((int) (server.Timing.TickRate * 6f)); // Long enough for the fork to be struck again.
            await server.WaitAssertion(() =>
            {
                Assert.That(server.EntMan.GetComponent<WGPsionComponent>(esper).Interference, Is.EqualTo(level), "The Esper isn't told what field they stand in.");
                Assert.That(server.System<WGPsionicsSystem>().TryCast((esper, server.EntMan.GetComponent<WGPsionComponent>(esper)), WGPsionics.Overdraw, null, null),
                    Is.EqualTo(level == WGEsperInterferenceLevel.Off), "Overdraw should only arm where it can borrow.");
                Assert.That(server.System<SharedInteractionSystem>().UseInHandInteraction(handler, fork), "The fork wouldn't ring.");
                Assert.That(server.EntMan.GetComponent<WGSurveyForkComponent>(fork).Interference, Is.EqualTo(level), "The fork missed the field.");
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DampenTakesOneMoreHoldForAPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid generator = default;
        await server.WaitPost(() =>
        {
            Floor(server, map);
            generator = Put(server, map, "WGEsperInterference", 0, 0);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var user = Put(server, map, "MobHuman", 3, 0);
            var target = Put(server, map, "MobHuman", 4, 1);
            var esper = psionics.MakePsion(user, 6, "WGPsionicKinesis").Value;
            var cost = server.ProtoMan.Index<WGPsionicPowerPrototype>("WGPsionicPull").Cost;
            server.System<WGEsperInterferenceSystem>().SetLevel((generator, server.EntMan.GetComponent<WGEsperInterferenceComponent>(generator)), WGEsperInterferenceLevel.Dampen);
            psionics.SetHolds(esper, 6);
            Assert.That(psionics.TryCast(esper, "WGPsionicPull", target, null));
            Assert.That(esper.Comp.Holds, Is.EqualTo(6 - cost - 1), "Dampen should take one more Hold.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheConsoleRunsItsRoomAndContainmentPutsItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var control = server.System<WGEsperLabControlSystem>();
        EntityUid desk = default, door = default, lamp = default, generator = default, coil = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            desk = Put(server, map, "WGEsperLabControl", 0, 3);
            door = Put(server, map, "WGEsperLabBlastDoor", 5, 0);
            lamp = Put(server, map, "WGEsperLabLamp", 3, 3);
            generator = Put(server, map, "WGEsperInterference", -3, 3);
            coil = Put(server, map, "WGFieldCalibrationCoil", -5, 0);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() =>
        {
            var ent = Desk(server, desk);
            control.SetCoil(ent, false);
            Assert.That(server.EntMan.GetComponent<ApcPowerReceiverComponent>(coil).PowerDisabled, "The coil didn't switch off.");
            control.SetLights(ent, WGEsperLabLights.Low);
            control.SetInterference(ent, WGEsperInterferenceLevel.Dampen);
            Assert.That(Level(server, generator), Is.EqualTo(WGEsperInterferenceLevel.Dampen));
            control.SetContained(ent, true);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed), "Containment left the lab door open.");
            Assert.That(Level(server, generator), Is.EqualTo(WGEsperInterferenceLevel.Silence));
            Assert.That(Desk(server, desk).Comp.Lights, Is.EqualTo(WGEsperLabLights.Emergency));
            control.SetContained(Desk(server, desk), false);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open), "Lifting containment left the door shut.");
            Assert.That(Level(server, generator), Is.EqualTo(WGEsperInterferenceLevel.Dampen), "Lifting containment lost the setting before it.");
            Assert.That(Desk(server, desk).Comp.Lights, Is.EqualTo(WGEsperLabLights.Low));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StillnessIsScoredAndMovingEndsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var control = server.System<WGEsperLabControlSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid desk = default, person = default, plate = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            desk = Put(server, map, "WGEsperLabControl", 0, 3);
            plate = Put(server, map, "WGEsperTestPlate", 0, 0);
            person = Put(server, map, "MobHuman", 3, 0);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() =>
        {
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.Stillness, out _), Is.False, "A trial began with nobody chosen.");
            Assert.That(control.SetSubject(Desk(server, desk), person), "The desk can't see someone in the room.");
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.BlindPlate, out _), Is.False, "One plate can't be a blind choice.");
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.Stillness, out var why), why);
            Assert.That(State(server, plate), Is.EqualTo(WGEsperPlateState.Armed));
            transform.SetCoordinates(person, Tile(map, 0, 0));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(State(server, plate), Is.EqualTo(WGEsperPlateState.Recording), "The plate didn't start recording.");
            transform.SetCoordinates(person, Tile(map, 3, 0));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate / 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(State(server, plate), Is.EqualTo(WGEsperPlateState.Interrupted));
            Assert.That(Desk(server, desk).Comp.Trial, Is.Null, "Moving off the plate didn't end the trial.");
            transform.SetCoordinates(person, Tile(map, 0, 0));
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.Stillness, out _));
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 21.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Desk(server, desk).Comp.Trial, Is.Null, "Twenty seconds of stillness didn't finish the trial.");
            Assert.That(Desk(server, desk).Comp.Results, Has.Count.EqualTo(2));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBlindPlateAndTheControlledCastAreJudgedByPlate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var control = server.System<WGEsperLabControlSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid desk = default, person = default;
        var plates = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            Floor(server, map);
            desk = Put(server, map, "WGEsperLabControl", 0, 3);
            foreach (var x in new[] { -3, 0, 3 })
                plates.Add(Put(server, map, "WGEsperTestPlate", x, 0));
            person = Put(server, map, "MobHuman", 0, -3);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() =>
        {
            control.SetSubject(Desk(server, desk), person);
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.BlindPlate, out var why), why);
        });

        // Right, then wrong.
        foreach (var right in new[] { true, false })
        {
            await server.WaitAssertion(() =>
            {
                var live = Desk(server, desk).Comp.Trial!.Plate!.Value;
                var step = right ? live : plates.First(p => p != live);
                transform.SetCoordinates(person, server.EntMan.GetComponent<TransformComponent>(step).Coordinates);
            });
            await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(Desk(server, desk).Comp.Trial!.Hits, Is.EqualTo(1), right ? "The live plate wasn't counted." : "A dead plate was counted.");
                transform.SetCoordinates(person, Tile(map, 0, -3));
            });
            await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Desk(server, desk).Comp.Trial!.Round, Is.EqualTo(3));

            var esper = psionics.MakePsion(person, 6, "WGPsionicKinesis").Value;
            Assert.That(control.StartTrial(Desk(server, desk), WGEsperTrialKind.ControlledCast, out var why), why);
            var marked = Desk(server, desk).Comp.Trial!.Plate!.Value;
            var target = server.EntMan.SpawnAttachedTo("MobHuman", server.EntMan.GetComponent<TransformComponent>(marked).Coordinates);
            psionics.SetHolds(esper, 6);
            Assert.That(psionics.TryCast(esper, "WGPsionicPull", target, null));
            Assert.That(Desk(server, desk).Comp.Trial!.Hits, Is.EqualTo(1), "A clean cast on the marked plate wasn't counted.");
            Assert.That(Desk(server, desk).Comp.Log, Is.Not.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void LuckIsTheChanceOfGuessingAtLeastThatWell()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGEsperLabControlSystem.Luck(0, 5, 0.25f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(WGEsperLabControlSystem.Luck(5, 5, 0.25f), Is.EqualTo(1f / 1024f).Within(0.0001f));
            Assert.That(WGEsperLabControlSystem.Luck(4, 5, 0.25f), Is.EqualTo(16f / 1024f).Within(0.0001f));
        });
    }

    [Test]
    public async Task TheCatIsInTwoPlacesUntilSomeoneDecides()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var cats = server.System<WGEsperLabCatSystem>();
        await server.WaitAssertion(() =>
        {
            Floor(server, map, 19, 19); // Room for three hops, so she never lands in a corner with nowhere to go.
            var user = Put(server, map, "MobHuman", 4, -3);
            var cat = Put(server, map, "WGEsperLabCat", 0, 0);
            var ent = (cat, server.EntMan.GetComponent<WGEsperLabCatComponent>(cat));
            var transform = server.System<SharedTransformSystem>();

            Assert.That(cats.Split(ent), "She couldn't find a second place on an empty floor.");
            Assert.That(cats.Split(ent), Is.False, "She was in three places.");
            var echo = ent.Item2.Other!.Value;
            var there = transform.GetMapCoordinates(echo).Position;
            transform.SetCoordinates(user, server.EntMan.GetComponent<TransformComponent>(echo).Coordinates); // Within Resonance's reach.
            Assert.That(cats.Observe(user, echo), "Resonance couldn't settle her.");
            Assert.That(ent.Item2.Other, Is.Null);
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(cat).Position, there), Is.LessThan(0.1f), "Resonance should put her where it looked.");
            Assert.That(cats.Observe(user, cat), Is.False, "There was nothing left to settle.");

            Assert.That(cats.Split(ent));
            var here = transform.GetMapCoordinates(cat).Position;
            cats.Settle(ent, true);
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(cat).Position, here), Is.LessThan(0.1f));

            var shock = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Shock"), 50);
            server.System<DamageableSystem>().TryChangeDamage(cat, shock);
            Assert.That(server.EntMan.GetComponent<DamageableComponent>(cat).TotalDamage.Float(), Is.Zero, "Something hurt the cat.");
            Assert.That(Vector2.Distance(transform.GetMapCoordinates(cat).Position, here), Is.GreaterThan(1f), "She should have been somewhere else.");
            Assert.That(server.EntMan.GetComponent<MetaDataComponent>(cat).EntityName, Is.EqualTo("Perhaps"), "A number tells the two of her apart.");
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() => Assert.That(server.EntMan.Count<WGEsperLabCatComponent>(), Is.EqualTo(1), "Some of her was left over."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheTestRoomIsFurnishedAndTheConsoleReachesAllOfIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var control = server.System<WGEsperLabControlSystem>();
        var placed = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            Floor(server, map, 11, 7);
            placed = control.Furnish(map.Grid);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        await server.WaitAssertion(() =>
        {
            foreach (var uid in placed)
            {
                if (!server.EntMan.HasComponent<WGEsperLabCatComponent>(uid))
                    Assert.That(server.EntMan.GetComponent<TransformComponent>(uid).Anchored, $"{server.EntMan.ToPrettyString(uid)} isn't fixed down.");
            }

            var desk = Desk(server, placed.Single(server.EntMan.HasComponent<WGEsperLabControlComponent>));
            var far = Put(server, map, "MobHuman", 10, -6);
            Assert.That(control.SetSubject(desk, far), "The console can't see the far corner.");
            Assert.That(server.System<WGPsionicMachinesSystem>().HasPower(desk), "Snuff finds nothing to switch off in it.");
            control.SetInterference(desk, WGEsperInterferenceLevel.Silence);
            foreach (var (x, y) in new[] { (2, 0), (10, 0), (2, 6), (10, 6), (2, -6), (10, -6), (6, 0) })
            {
                server.System<SharedTransformSystem>().SetCoordinates(far, Tile(map, x, y));
                Assert.That(server.System<WGEsperInterferenceSystem>().At(far, out _), Is.EqualTo(WGEsperInterferenceLevel.Silence), $"No interference at {x}, {y}.");
            }

            control.RecordHunt(far, true);
            Assert.That(desk.Comp.Log[0], Does.Contain(server.ResolveDependency<ILocalizationManager>().GetString("wg-esper-log-hunt-started")));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A floor with air round the middle of the test grid.</summary>
    private static void Floor(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, int wide = 6, int high = 4)
    {
        server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
        var maps = server.System<SharedMapSystem>();
        var grid = map.Grid;
        for (var x = -wide; x <= wide; x++)
        for (var y = -high; y <= high; y++)
            maps.SetTile(grid, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
    }

    private static EntityCoordinates Tile(TestMapData map, int x, int y)
    {
        return new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f);
    }

    private static EntityUid Put(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, string prototype, int x, int y)
    {
        var uid = server.EntMan.SpawnAttachedTo(prototype, Tile(map, x, y));
        if (server.EntMan.HasComponent<ApcPowerReceiverComponent>(uid))
            server.System<PowerReceiverSystem>().SetNeedsPower(uid, false);
        return uid;
    }

    private static Entity<WGEsperLabControlComponent> Desk(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid)
    {
        return (uid, server.EntMan.GetComponent<WGEsperLabControlComponent>(uid));
    }

    private static WGEsperInterferenceLevel Level(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid)
    {
        return server.EntMan.GetComponent<WGEsperInterferenceComponent>(uid).Level;
    }

    private static WGEsperPlateState State(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid)
    {
        return server.EntMan.GetComponent<WGEsperTestPlateComponent>(uid).State;
    }
}
