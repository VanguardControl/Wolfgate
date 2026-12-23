#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.Drone.Components;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.SafeZones;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Maps;
using Content.Shared._Mono;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.SafeZones;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SafeZones;

/// <summary>A ship that fires in a safe zone is warned, then carried out unharmed if it goes on, and nobody else is.</summary>
[TestFixture]
[TestOf(typeof(WGSafeZoneSystem))]
public sealed class WGSafeZoneTest
{
    private const float Radius = 60f;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestSafeZoneGun
  components:
  - type: Transform
    anchored: true
  - type: Gun
  - type: FireControllable

- type: entity
  id: WGTestSafeZoneMiningLaser
  parent: WGTestSafeZoneGun
  components:
  - type: WGMiningBeamEmitter
";

    /// <summary>A station with a small, quick safe zone, and a ship with a gun a way off to its side.</summary>
    private static async Task<(EntityUid Station, EntityUid Ship, EntityUid Gun, MapId Map)> Build(TestPair pair, float distance = 25f,
        string gunId = "WGTestSafeZoneGun")
    {
        var map = await pair.CreateTestMap();
        EntityUid station = default, ship = default, gun = default;
        await pair.Server.WaitPost(() =>
        {
            var em = pair.Server.EntMan;
            em.DeleteEntity(map.Grid);
            station = DrydockTest.CreateShip(pair, map.MapId, new Vector2(-4.5f, -4.5f));
            DrydockTest.SetFloor(pair, station, 9);
            em.AddComponent(station, new WGSafeZoneComponent
            {
                Radius = Radius,
                Reach = 200f,
                Grace = TimeSpan.FromSeconds(2),
                Rest = TimeSpan.FromSeconds(20),
                GunLock = TimeSpan.FromSeconds(2.5),
                Defence = TimeSpan.FromSeconds(4),
            });
            ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(distance, -2.5f));
            DrydockTest.SetFloor(pair, ship, 5);
            gun = DrydockTest.SpawnAnchored(pair, ship, gunId, new Vector2i(2, 2));
        });
        await pair.Server.WaitRunTicks(2);
        return (station, ship, gun, map.MapId);
    }

    /// <summary>Reports a shot of a ship gun, as the gun system does.</summary>
    private static async Task Fire(TestPair pair, EntityUid gun)
    {
        await pair.Server.WaitPost(() =>
        {
            var em = pair.Server.EntMan;
            var ev = new GunShotEvent(gun, new List<(EntityUid? Uid, IShootable Shootable)>(), em.GetComponent<TransformComponent>(gun).Coordinates);
            em.EventBus.RaiseLocalEvent(gun, ref ev);
        });
    }

    /// <summary>Fires, waits out the grace and fires again, so the beam takes the ship if it may.</summary>
    private static async Task FireTwice(TestPair pair, EntityUid gun)
    {
        await Fire(pair, gun);
        await pair.RunSeconds(2.5f);
        await Fire(pair, gun);
        await pair.RunSeconds(0.2f);
    }

    private static float Distance(TestPair pair, EntityUid ship)
    {
        var middle = Vector2.Transform(new Vector2(2.5f, 2.5f), pair.Server.System<SharedTransformSystem>().GetWorldMatrix(ship));
        return middle.Length();
    }

    [Test]
    public async Task AShipThatFiresOnIsCarriedOutAndLetGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var (_, ship, gun, _) = await Build(pair);

        await Fire(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(ship), "The first shot is warned.");
            Assert.That(em.GetComponent<WGSafeZoneWarnedComponent>(ship).Held, Is.False);
        });

        await pair.RunSeconds(1.2f);
        await Fire(pair, gun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(ship), Is.False, "A shot inside the grace is not held against it."));

        await pair.RunSeconds(1.2f);
        await Fire(pair, gun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship), "A shot after the grace has it taken.");
            Assert.That(em.GetComponent<WGSafeZoneWarnedComponent>(ship).Held);

            var shot = new AttemptShootEvent(gun, null);
            em.EventBus.RaiseLocalEvent(gun, ref shot);
            Assert.That(shot.Cancelled, "A held ship can't fire.");

            var body = em.GetComponent<PhysicsComponent>(ship);
            physics.ApplyForce(ship, new Vector2(-1e6f, 0f), body: body);
            zones.UpdateBeforeSolve(false, 1f / 30f);
            var force = body.Force;
            Assert.That(force.Length(), Is.LessThan(0.1f), "No thrust works against the beam.");
        });

        for (var i = 0; i < 40 && zones.IsHeld(ship); i++)
        {
            await pair.RunSeconds(0.5f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship), Is.False, "It should have been carried out by now.");
            Assert.That(Distance(pair, ship), Is.GreaterThan(Radius));
            Assert.That(em.GetComponent<PhysicsComponent>(ship).LinearVelocity.Length(), Is.LessThan(1f), "It is left at rest.");

            var shot = new AttemptShootEvent(gun, null);
            em.EventBus.RaiseLocalEvent(gun, ref shot);
            Assert.That(shot.Cancelled, Is.False, "Its guns are its own again.");

            // Back in and firing at once: it isn't taken again until its rest is over.
            server.System<SharedTransformSystem>().SetWorldPosition(ship, new Vector2(25f, -2.5f));
        });
        await Fire(pair, gun);
        await pair.RunSeconds(0.7f);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(ship), Is.False, "A ship just let go is not taken again."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBeamGoesRoundAnotherShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (_, ship, gun, map) = await Build(pair);
        EntityUid parked = default;
        await server.WaitPost(() =>
        {
            parked = DrydockTest.CreateShip(pair, map, new Vector2(40f, -2.5f));
            DrydockTest.SetFloor(pair, parked, 5);
        });

        await FireTwice(pair, gun);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(ship)));
        for (var i = 0; i < 60 && zones.IsHeld(ship); i++)
        {
            await pair.RunSeconds(0.5f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Distance(pair, ship), Is.GreaterThan(Radius), "It should still get out.");
            Assert.That(Vector2.Distance(xforms.GetWorldPosition(parked), new Vector2(40f, -2.5f)), Is.LessThan(0.1f), "The parked ship is not touched.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HitsFromOutsideCountAndScratchesDont()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var (station, ship, gun, _) = await Build(pair, 100f);

        await Fire(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(ship), Is.False, "Firing outside the zone is nobody's business.");
            var scratch = new WGCrewHullHitEvent(station, ship, 2f);
            em.EventBus.RaiseLocalEvent(station, ref scratch, true);
            Assert.That(zones.IsWarned(ship), Is.False, "A mining laser's pulse is no attack.");
            var hit = new WGCrewHullHitEvent(station, ship, 40f);
            em.EventBus.RaiseLocalEvent(station, ref hit, true);
            Assert.That(zones.IsWarned(ship), "A shell on the station is.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Another armed ship, whose hits count as a player ship's.</summary>
    private static (EntityUid Ship, EntityUid Gun) AddShip(TestPair pair, MapId map, Vector2 at)
    {
        var ship = DrydockTest.CreateShip(pair, map, at);
        DrydockTest.SetFloor(pair, ship, 5);
        pair.Server.EntMan.AddComponent<ShipOwnershipComponent>(ship);
        return (ship, DrydockTest.SpawnAnchored(pair, ship, "WGTestSafeZoneGun", new Vector2i(2, 2)));
    }

    private static async Task Hit(TestPair pair, EntityUid struck, EntityUid attacker)
    {
        await pair.Server.WaitPost(() =>
        {
            var hit = new WGCrewHullHitEvent(struck, attacker, 40f);
            pair.Server.EntMan.EventBus.RaiseLocalEvent(struck, ref hit, true);
        });
    }

    [Test]
    public async Task AShipThatOnlyShootsBackIsNotTowed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (_, aggressor, aggressorGun, map) = await Build(pair);
        EntityUid victim = default, victimGun = default;
        await server.WaitPost(() =>
        {
            server.EntMan.AddComponent<ShipOwnershipComponent>(aggressor);
            (victim, victimGun) = AddShip(pair, map, new Vector2(-30f, -2.5f));
        });

        await Fire(pair, aggressorGun);
        await Hit(pair, victim, aggressor);
        await Fire(pair, victimGun);
        await Hit(pair, aggressor, victim);
        await pair.RunSeconds(2.5f);
        await Hit(pair, victim, aggressor);
        await Fire(pair, victimGun);
        await Hit(pair, aggressor, victim);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(aggressor), "Being shot back at is no excuse for the one who started it.");
            Assert.That(zones.IsWarned(victim), "The other is warned.");
            Assert.That(zones.IsHeld(victim), Is.False, "And no more than that.");
        });

        // Nothing has hit it for longer than its defence lasts.
        await pair.RunSeconds(4.5f);
        await Fire(pair, victimGun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(victim), "Going on after its attacker stopped is an offence."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHitOnATowedShipGetsNoGrace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (_, ship, gun, map) = await Build(pair);
        EntityUid hunter = default;
        await server.WaitPost(() => (hunter, _) = AddShip(pair, map, new Vector2(120f, -2.5f)));

        await FireTwice(pair, gun);
        await Hit(pair, ship, hunter);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship));
            Assert.That(zones.IsHeld(hunter), "The first hit on a towed ship has the shooter taken.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DockedCraftLoseTheirGunsUntilTheyLeave()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var (_, ship, gun, map) = await Build(pair);
        EntityUid craft = default, craftGun = default, port = default;
        await server.WaitPost(() =>
        {
            // Side by side, a port in each facing the other.
            (craft, craftGun) = AddShip(pair, map, new Vector2(25f, 2.6f));
            port = CargoDeck.AddPort(em, craft, new Vector2(2.5f, 0.5f), 0f);
            CargoDeck.Dock(em, CargoDeck.AddPort(em, ship, new Vector2(2.5f, 4.5f), 180f), port);
        });

        await FireTwice(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship));
            Assert.That(zones.IsHeld(craft), "What is docked to it goes along.");
            Assert.That(zones.GunsLocked(craft));
        });

        await Fire(pair, craftGun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(craft), Is.False, "A craft that is held already isn't judged.");
            server.System<DockingSystem>().Undock((port, em.GetComponent<DockingComponent>(port)));
        });
        await pair.RunSeconds(1.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(craft), Is.False, "It left the beam when it undocked.");
            Assert.That(zones.GunsLocked(craft), Is.False);
            Assert.That(zones.IsHeld(ship), "The other is still held.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Two armed ships outside the zone, with a short lapse for their fights.</summary>
    private static async Task<(EntityUid One, EntityUid OneGun, EntityUid Two, EntityUid TwoGun, MapId Map)> BuildRivals(TestPair pair)
    {
        var (_, _, _, map) = await Build(pair, 150f);
        (EntityUid Ship, EntityUid Gun) one = default, two = default;
        await pair.Server.WaitPost(() =>
        {
            pair.Server.ResolveDependency<IConfigurationManager>().SetCVar(SafeZoneCVars.FightLapse, 4f);
            one = AddShip(pair, map, new Vector2(100f, -2.5f));
            two = AddShip(pair, map, new Vector2(-105f, -2.5f));
        });
        return (one.Ship, one.Gun, two.Ship, two.Gun, map);
    }

    /// <summary>Puts both rivals inside the zone, clear of the station and each other.</summary>
    private static async Task BringIn(TestPair pair, EntityUid one, EntityUid two)
    {
        // A hit on the same ship counts once a second.
        await pair.RunSeconds(1.1f);
        await pair.Server.WaitPost(() =>
        {
            var xforms = pair.Server.System<SharedTransformSystem>();
            xforms.SetWorldPosition(one, new Vector2(25f, -2.5f));
            xforms.SetWorldPosition(two, new Vector2(-30f, -2.5f));
        });
    }

    private static async Task EndRivals(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.ResolveDependency<IConfigurationManager>()
            .SetCVar(SafeZoneCVars.FightLapse, SafeZoneCVars.FightLapse.DefaultValue));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFightCarriedInGoesOnUntilOneStops()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (one, oneGun, two, twoGun, _) = await BuildRivals(pair);

        await Hit(pair, two, one);
        await Hit(pair, one, two);
        await BringIn(pair, one, two);
        for (var i = 0; i < 3; i++)
        {
            await Fire(pair, oneGun);
            await Hit(pair, two, one);
            await Fire(pair, twoGun);
            await Hit(pair, one, two);
            await pair.RunSeconds(1.5f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(one), Is.False, "They were at it before they came in.");
            Assert.That(zones.IsWarned(two), Is.False, "Both of them.");
        });

        await pair.RunSeconds(3f);
        await Hit(pair, two, one);
        await Fire(pair, twoGun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(one), "After a lull the fight is over, and this is a new one.");
            Assert.That(zones.IsHeld(two), Is.False);
        });

        // The other shoots back at it for as long as it is hit, which doesn't bring the old fight back.
        await Hit(pair, one, two);
        await pair.RunSeconds(2.5f);
        await Hit(pair, two, one);
        await Fire(pair, twoGun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(one), "The one who started again is taken.");
            Assert.That(zones.IsHeld(two), Is.False, "The one who shot back is not.");
        });
        await EndRivals(pair);
    }

    [Test]
    public async Task AFightCarriedInCoversNobodyElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (one, _, two, _, map) = await BuildRivals(pair);
        EntityUid bystander = default, third = default;
        await server.WaitPost(() =>
        {
            (bystander, _) = AddShip(pair, map, new Vector2(-2.5f, 25f));
            (third, _) = AddShip(pair, map, new Vector2(-2.5f, -30f));
        });

        await Hit(pair, two, one);
        await Hit(pair, one, two);
        await BringIn(pair, one, two);
        await Hit(pair, two, one);
        await Hit(pair, one, two);
        await Hit(pair, bystander, one);
        await Hit(pair, two, third);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(one), "It has no fight with this one.");
            Assert.That(zones.IsWarned(third), "Nor has a ship that joins in.");
            Assert.That(zones.IsWarned(two), Is.False);
        });

        await pair.RunSeconds(2.5f);
        await Hit(pair, bystander, one);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(one), "Going on at a newcomer brings the beam, fight or no fight."));
        await EndRivals(pair);
    }

    [Test]
    public async Task OneShotFromOutsideBuysNoFight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (sniper, _, victim, victimGun, _) = await BuildRivals(pair);

        await Hit(pair, victim, sniper);
        await BringIn(pair, sniper, victim);
        await Fire(pair, victimGun);
        await Hit(pair, sniper, victim);
        await server.WaitAssertion(() => Assert.That(zones.IsWarned(victim), Is.False, "A ship hit outside may answer inside."));

        await Hit(pair, victim, sniper);
        await server.WaitAssertion(() => Assert.That(zones.IsWarned(sniper), "The answer gave the one who shot first no fight."));
        await pair.RunSeconds(2.5f);
        await Hit(pair, victim, sniper);
        await Hit(pair, sniper, victim);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(sniper));
            Assert.That(zones.IsHeld(victim), Is.False);
        });
        await EndRivals(pair);
    }

    [Test]
    public async Task AFightEndsWhenOneLeaves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var zones = server.System<WGSafeZoneSystem>();
        var (one, _, two, _, _) = await BuildRivals(pair);

        await Hit(pair, two, one);
        await Hit(pair, one, two);
        await BringIn(pair, one, two);
        await Hit(pair, two, one);
        await Hit(pair, one, two);
        await pair.RunSeconds(1.1f);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetWorldPosition(one, new Vector2(140f, -2.5f)));
        await Hit(pair, two, one);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(one), "It left, and is now shooting in from outside.");
            Assert.That(zones.IsWarned(two), Is.False);
        });
        await EndRivals(pair);
    }

    [Test]
    public async Task ATowCutShortGivesNoRest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var (station, ship, gun, _) = await Build(pair);

        await FireTwice(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship));
            em.GetComponent<WGSafeZoneComponent>(station).RaidUntil = TimeSpan.MaxValue;
        });
        await pair.RunSeconds(1.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship), Is.False, "A raid has the beam let go.");
            Assert.That(zones.GunsLocked(ship), Is.False);
            em.GetComponent<WGSafeZoneComponent>(station).RaidUntil = TimeSpan.Zero;
        });

        await pair.RunSeconds(2.5f);
        await Fire(pair, gun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(zones.IsHeld(ship), "It has its grace and no more."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ToolsAndProtectedShipsAreLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var (_, miner, laser, map) = await Build(pair, gunId: "WGTestSafeZoneMiningLaser");
        EntityUid staff = default, staffGun = default, anchored = default, anchoredGun = default;
        await server.WaitPost(() =>
        {
            staff = DrydockTest.CreateShip(pair, map, new Vector2(-30f, -2.5f));
            DrydockTest.SetFloor(pair, staff, 5);
            staffGun = DrydockTest.SpawnAnchored(pair, staff, "WGTestSafeZoneGun", new Vector2i(2, 2));
            em.AddComponent<GridGodModeComponent>(staff);

            anchored = DrydockTest.CreateShip(pair, map, new Vector2(-2.5f, 25f));
            DrydockTest.SetFloor(pair, anchored, 5);
            anchoredGun = DrydockTest.SpawnAnchored(pair, anchored, "WGTestSafeZoneGun", new Vector2i(2, 2));
            em.AddComponent<ForceAnchorComponent>(anchored);
        });

        await Fire(pair, laser);
        await Fire(pair, staffGun);
        await FireTwice(pair, anchoredGun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(miner), Is.False, "A mining laser is a tool.");
            Assert.That(zones.IsWarned(staff), Is.False, "Staff protect this one.");
            Assert.That(zones.IsWarned(anchored), "One that can't be moved is warned.");
            Assert.That(zones.IsHeld(anchored), Is.False, "And left where it is.");
            Assert.That(zones.GunsLocked(anchored), "With its guns locked.");
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() => Assert.That(zones.GunsLocked(anchored), Is.False, "Only for a while."));
        await Fire(pair, anchoredGun);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(zones.GunsLocked(anchored), "And again if it goes on."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARaidHasTheStationStandAside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var (_, ship, gun, map) = await Build(pair);
        EntityUid drone = default, droneGun = default;
        await server.WaitPost(() =>
        {
            drone = DrydockTest.CreateShip(pair, map, new Vector2(-30f, -2.5f));
            DrydockTest.SetFloor(pair, drone, 5);
            droneGun = DrydockTest.SpawnAnchored(pair, drone, "WGTestSafeZoneGun", new Vector2i(2, 2));
            em.AddComponent<HostileDroneGridComponent>(drone);
        });

        await Fire(pair, droneGun);
        await Fire(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(drone), Is.False);
            Assert.That(zones.IsWarned(ship), Is.False, "Firing back at raiders is no offence.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwitchingItOffFreesEveryone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zones = server.System<WGSafeZoneSystem>();
        var config = server.ResolveDependency<IConfigurationManager>();
        var (_, ship, gun, _) = await Build(pair);

        await FireTwice(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship));
            config.SetCVar(SafeZoneCVars.Enabled, false);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsHeld(ship), Is.False);
            Assert.That(em.HasComponent<WGSafeZoneWarnedComponent>(ship), Is.False);
        });
        await Fire(pair, gun);
        await server.WaitAssertion(() =>
        {
            Assert.That(zones.IsWarned(ship), Is.False);
            config.SetCVar(SafeZoneCVars.Enabled, true);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaelestinusHasASafeZone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var station = server.ResolveDependency<IPrototypeManager>().Index<GameMapPrototype>("Frontier").Stations["Frontier"];
            Assert.That(station.gridComponents.ContainsKey("WGSafeZone"), "Central should have a safe zone.");
        });
        await pair.CleanReturnAsync();
    }
}
