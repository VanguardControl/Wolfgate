#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Mono.Detection;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Physics.Controllers;
using Content.Shared._Crescent.DroneControl;
using Content.Shared._Mono.Detection;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.ColdStorage;

public sealed partial class GridStasisHooksTest
{
    /// <summary>
    /// A ship an NPC flies stays awake with someone in far range and sleeps, its hull stopped, once everyone is past it.
    /// It wakes with its way on for someone in far wake range, and not before.
    /// </summary>
    [Test]
    public async Task AShipAnNpcFliesSleepsAloneAndWakesForCompany()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();
        var range = WGStasisCVars.FarRange.DefaultValue;
        var wakeRange = WGStasisCVars.FarWakeRange.DefaultValue;
        var origin = new Vector2(0f, 1000f);
        var way = new Vector2(10f, 0f);
        Wreck ship = default!;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            ship = BuildWreck(pair, map.MapId, origin);
            Helm(ship, new EntityCoordinates(map.MapUid, origin));
            SomeoneAt(range - 200f, 2f);
        });

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(ship.Grid), Is.False, "A ship slept with someone in far range.");

            await server.WaitPost(() =>
            {
                physics.SetLinearVelocity(ship.Grid, way);
                physics.SetAngularVelocity(ship.Grid, 0.2f);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(2.5f));
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                var body = entMan.GetComponent<PhysicsComponent>(ship.Grid);
                Assert.Multiple(() =>
                {
                    Assert.That(stasis.IsFarAsleep(ship.Grid), Is.True, "A ship nobody is in far range of stayed awake.");
                    Assert.That(Paused(entMan, ship.Goat), Is.True, "Its pilot stayed awake.");
                    Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero), "Its hull drifts on with nobody at the helm.");
                    Assert.That(body.AngularVelocity, Is.Zero, "Its hull turns on with nobody at the helm.");
                });
            });
            // Less than it was given, as a hull slows down by itself.
            var kept = stasis.Grids[ship.Grid].Way?.Linear.X ?? 0f;
            Assert.That(kept, Is.GreaterThan(0f), "The way it had on wasn't kept.");

            var slept = stasis.SleepTime(ship.Grid) ?? TimeSpan.Zero;
            await server.WaitRunTicks(pair.SecondsToTicks(1f));
            Assert.That(stasis.SleepTime(ship.Grid), Is.GreaterThan(slept), "Its time asleep doesn't grow.");

            // Between the two ranges it sleeps on.
            await server.WaitPost(() => SomeoneAt((range + wakeRange) / 2f, 1f));
            await Look(pair);
            Assert.That(stasis.IsInStasis(ship.Grid), Is.True, "A ship woke for someone outside the far wake range.");

            await server.WaitPost(() => SomeoneAt(wakeRange - 200f, 30f));
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                var body = entMan.GetComponent<PhysicsComponent>(ship.Grid);
                Assert.Multiple(() =>
                {
                    Assert.That(stasis.Grids[ship.Grid].State, Is.EqualTo(WGGridStasisState.Awake), "A ship slept on with someone in far wake range.");
                    Assert.That(Paused(entMan, ship.Goat), Is.False, "Its pilot stayed asleep.");
                    Assert.That(body.LinearVelocity.X, Is.GreaterThan(kept / 2f), "It lost the way it had on.");
                    Assert.That(body.AngularVelocity, Is.GreaterThan(0f), "It lost the turn it had on.");
                    Assert.That(stasis.SleepTime(ship.Grid), Is.Null, "An awake ship has a time asleep.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
        return;

        void SomeoneAt(float distance, float seconds)
        {
            var middle = server.System<SharedTransformSystem>().GetWorldPosition(ship.Grid) + new Vector2(Size / 2f);
            stasis.NoteArrival(new EntityCoordinates(map.MapUid, middle + new Vector2(0f, distance)), TimeSpan.FromSeconds(seconds));
        }

        void Helm(Wreck hull, EntityCoordinates goal)
        {
            entMan.EnsureComponent<ShipSteererComponent>(hull.Goat).Coordinates = goal;
        }
    }

    /// <summary>
    /// A ship flown for a player, on its way to people or with orders left stays awake with nobody near. One asleep on
    /// its way to an empty ship wakes once people are aboard that. With the switch off any ship an NPC flies stays awake.
    /// </summary>
    [Test]
    public async Task ShipsFlownForPeopleStayAwake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var objectives = server.System<WGCrewObjectiveSystem>();
        var map = await pair.CreateTestMap();
        Wreck crewed = default!, adrift = default!, autopilot = default!, drone = default!, owned = default!;
        Wreck hunter = default!, chaser = default!, ordered = default!, alone = default!;
        EntityUid body = default;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGStasisCVars.PlayerShips, true);
            server.CfgMan.SetCVar(WGStasisCVars.PlayerIdle, 0f);
            var nowhere = new EntityCoordinates(map.MapUid, Vector2.Zero);

            // Someone asleep aboard: awake itself, and no viewer for anything around it.
            crewed = Build(0f);
            var minds = entMan.System<SharedMindSystem>();
            body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(crewed.Grid, new Vector2(1.5f, 1.5f)));
            minds.TransferTo(minds.CreateMind(null), body);
            adrift = Build(400f);

            autopilot = Build(800f);
            var console = entMan.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(autopilot.Grid, new Vector2(1.5f, 1.5f)));
            entMan.EnsureComponent<ShipSteererComponent>(console).Coordinates = nowhere;

            drone = Build(1200f);
            entMan.EnsureComponent<DroneControlComponent>(drone.Goat);
            entMan.EnsureComponent<ShipSteererComponent>(drone.Goat).Coordinates = nowhere;

            owned = Build(1600f);
            entMan.EnsureComponent<ShuttleDeedComponent>(owned.Grid);
            entMan.EnsureComponent<ShipSteererComponent>(owned.Goat).Coordinates = nowhere;

            hunter = Build(2000f);
            entMan.EnsureComponent<ShipTargetingComponent>(hunter.Goat).Target = new EntityCoordinates(crewed.Grid, Vector2.Zero);
            chaser = Build(2400f);
            entMan.EnsureComponent<ShipSteererComponent>(chaser.Goat).Coordinates = new EntityCoordinates(adrift.Grid, Vector2.Zero);
            ordered = Build(2800f);
            entMan.EnsureComponent<ShipSteererComponent>(ordered.Goat).Coordinates = nowhere;
            Assert.That(objectives.SetQueue(ordered.Grid, "test", new List<WGCrewObjective>
            {
                new() { Kind = WGCrewObjectiveKind.GoTo, Position = new Vector2(0f, 20000f), Range = 100f },
            }), Is.True);
            alone = Build(3200f);
            entMan.EnsureComponent<ShipSteererComponent>(alone.Goat).Coordinates = nowhere;
        });

        try
        {
            await Look(pair, 4);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(stasis.IsInStasis(crewed.Grid), Is.False, "Precondition: the ship with someone aboard is awake.");
                    Assert.That(stasis.IsInStasis(adrift.Grid), Is.True, "Precondition: an ordinary wreck sleeps.");
                    Assert.That(stasis.IsInStasis(autopilot.Grid), Is.False, "A ship on autopilot went to sleep on its way.");
                    Assert.That(stasis.IsInStasis(drone.Grid), Is.False, "A player's drone went to sleep under orders.");
                    Assert.That(stasis.IsInStasis(owned.Grid), Is.False, "An owned ship went to sleep under way.");
                    Assert.That(stasis.IsInStasis(hunter.Grid), Is.False, "A ship went to sleep on its way to people.");
                    Assert.That(stasis.HasCompany(hunter.Grid), Is.True, "A ship on its way to people has nobody to keep others awake for.");
                    Assert.That(stasis.IsInStasis(ordered.Grid), Is.False, "A ship an admin crewed went to sleep with orders left.");
                    Assert.That(stasis.IsFarAsleep(chaser.Grid), Is.True, "A ship after an empty one stayed awake.");
                    Assert.That(stasis.IsFarAsleep(alone.Grid), Is.True, "A ship an NPC flies stayed awake with nobody near.");
                    Assert.That(stasis.IsFarAsleep(adrift.Grid), Is.False, "A wreck counts as a ship an NPC flies.");
                });

                objectives.Cancel(ordered.Grid, "test");
                MoveBody(adrift);
            });

            await Look(pair, 4);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsFarAsleep(ordered.Grid), Is.True, "A ship with no orders left stayed awake.");
                Assert.That(stasis.IsInStasis(chaser.Grid), Is.False, "A ship slept on once people were aboard the one it is after.");
                MoveBody(crewed);
                server.CfgMan.SetCVar(WGStasisCVars.FarShips, false);
            });

            await Look(pair, 4);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(alone.Grid) || stasis.IsInStasis(chaser.Grid), Is.False, "With the switch off a ship an NPC flies sleeps.");
                Assert.That(stasis.IsInStasis(adrift.Grid), Is.True, "The switch woke a wreck nobody flies.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGStasisCVars.PlayerShips, WGStasisCVars.PlayerShips.DefaultValue);
                server.CfgMan.SetCVar(WGStasisCVars.PlayerIdle, WGStasisCVars.PlayerIdle.DefaultValue);
                server.CfgMan.SetCVar(WGStasisCVars.FarShips, WGStasisCVars.FarShips.DefaultValue);
                server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
            });
        }

        await pair.CleanReturnAsync();
        return;

        Wreck Build(float x) => BuildWreck(pair, map.MapId, new Vector2(x, 1000f));

        void MoveBody(Wreck to)
        {
            entMan.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(to.Grid, new Vector2(1.5f, 1.5f)));
        }
    }

    /// <summary>Two ships NPCs fly that shoot at each other with nobody near sleep through it; a hit by anyone else wakes one.</summary>
    [Test]
    public async Task AFightNobodySeesWakesNobody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        var origin = new Vector2(0f, 1000f);
        Wreck one = default!, other = default!, stranger = default!;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            one = BuildWreck(pair, map.MapId, origin);
            other = BuildWreck(pair, map.MapId, origin + new Vector2(400f, 0f));
            stranger = BuildWreck(pair, map.MapId, origin + new Vector2(800f, 0f));
            entMan.EnsureComponent<ShipTargetingComponent>(one.Goat).Target = new EntityCoordinates(other.Grid, Vector2.Zero);
            entMan.EnsureComponent<ShipTargetingComponent>(other.Goat).Target = new EntityCoordinates(one.Grid, Vector2.Zero);
        });

        try
        {
            await Look(pair, 4);
            Assert.That(stasis.IsFarAsleep(one.Grid) && stasis.IsFarAsleep(other.Grid), Is.True, "Precondition: both sleep.");

            await server.WaitAssertion(() =>
            {
                Hit(other);
                var blast = new ExplosionShockwaveEvent(new MapCoordinates(origin + new Vector2(2.5f, 2.5f), map.MapId), 3, null);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref blast);
                Assert.That(stasis.IsInStasis(one.Grid), Is.True, "The last shots of a fight nobody sees woke a ship.");

                Hit(stranger);
                Assert.That(stasis.IsInStasis(one.Grid), Is.False, "A ship slept through a hit from someone outside the fight.");
                Assert.That(stasis.IsInStasis(other.Grid), Is.True, "The ship that wasn't hit woke.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
        return;

        void Hit(Wreck attacker)
        {
            var hit = new WGCrewHullHitEvent(one.Grid, attacker.Grid);
            entMan.EventBus.RaiseLocalEvent(one.Grid, ref hit, true);
        }
    }

    /// <summary>A grid in stasis shows the heat it went in with, so it stays on any radar that had it.</summary>
    [Test]
    public async Task AGridInStasisKeepsItsHeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        Wreck ship = default!;

        await server.WaitPost(() =>
        {
            ship = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            entMan.EnsureComponent<ThermalSignatureComponent>(ship.Item);
            entMan.EnsureComponent<PassiveThermalSignatureComponent>(ship.Item).Signature = 1000f;
        });

        // Long enough for every signature to have its turn and the grid to get its total.
        await server.WaitRunTicks(pair.SecondsToTicks(7f));
        Assert.That(Heat(), Is.GreaterThan(0f), "Precondition: the ship gives off heat.");

        await Enable(pair);
        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(ship.Grid), Is.True, "Precondition: the ship sleeps.");
            var before = Heat();
            await server.WaitRunTicks(pair.SecondsToTicks(3f));
            Assert.That(Heat(), Is.EqualTo(before), "A ship in stasis went cold, which takes it off radar.");

            await server.WaitPost(() => stasis.Wake(ship.Grid));
            await server.WaitRunTicks(pair.SecondsToTicks(7f));
            Assert.That(Heat(), Is.GreaterThan(0f), "A ship that woke gives off no heat.");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
        return;

        float Heat() => entMan.GetComponent<ThermalSignatureComponent>(ship.Grid).TotalHeat;
    }

    /// <summary>A pilot paused with its ship stays at the helm and gives no thrust.</summary>
    [Test]
    public async Task APausedPilotGivesNoThrust()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ship = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            entMan.EnsureComponent<ShipSteererComponent>(ship.Goat).Coordinates = new EntityCoordinates(map.MapUid, new Vector2(0f, 3000f));
            Assert.That(Ask(ship).Input, Is.Not.Null, "Precondition: awake, it steers for a point 2 km off.");

            entMan.System<MetaDataSystem>().SetEntityPaused(ship.Goat, true);
            var asleep = Ask(ship);
            Assert.That(asleep.GotInput, Is.True, "A paused pilot lost the helm.");
            Assert.That(asleep.Input, Is.Null, "A paused pilot still gives thrust.");
            entMan.DeleteEntity(ship.Grid);
        });

        await pair.CleanReturnAsync();
        return;

        GetShuttleInputsEvent Ask(Wreck ship)
        {
            var ask = new GetShuttleInputsEvent(0.1f, ship.Grid);
            entMan.EventBus.RaiseLocalEvent(ship.Goat, ref ask);
            return ask;
        }
    }
}
