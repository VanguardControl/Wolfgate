#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.DockingTube;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Traders;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.DroneControl;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Traders;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Station.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.ColdStorage;

/// <summary>When a ship somebody owns goes into stasis, what keeps it awake, who is told, and that what reaches for it from afar wakes it.</summary>
[TestFixture]
[TestOf(typeof(WGGridStasisSystem))]
public sealed class GridStasisPlayerShipsTest
{
    private const int Size = 5;
    private static readonly Vector2 Far = new(5000f, 5000f);

    /// <summary>A ship with charge in its APC sleeps once nobody has been within 64 m for its own wait, deed or not, and wakes for someone who is.</summary>
    [Test]
    public async Task AnOwnedShipSleepsAfterItsOwnWait()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        var viewer = await PlanetFixture.AttachViewer(pair, map.MapUid, Far);
        var origin = new Vector2(300f, 0f);
        EntityUid ship = default, apc = default, claimed = default;

        await Enable(pair, 3f);
        await server.WaitPost(() =>
        {
            ship = BuildShip(pair, map.MapId, origin);
            apc = entMan.SpawnAttachedTo("APCBasic", new EntityCoordinates(ship, new Vector2(1.5f, 1.5f)));

            // Claimed from its crew: an owner on its register, but no deed out for it.
            claimed = BuildHull(pair, map.MapId, origin + new Vector2(0f, 1000f));
            entMan.AddComponent<WGCrewShipProfileComponent>(claimed);
            entMan.EnsureComponent<WGShipAccessComponent>(claimed).OwnerUsers.Add(new NetUserId(Guid.NewGuid()));
        });

        try
        {
            // Anything else left alone would sleep at once here.
            await Look(pair);
            Assert.That(stasis.Grids[claimed].Policy, Is.EqualTo(WGStasisPolicy.PlayerShip), "A hull with an owner on its register isn't a player's ship.");
            await Move(pair, viewer, map.MapUid, At(origin, 50f));
            await server.WaitRunTicks(pair.SecondsToTicks(4f));
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<BatteryComponent>(apc).CurrentCharge, Is.GreaterThan(0f), "Precondition: the ship has power.");
                Assert.That(stasis.IsAsleep(ship), Is.False, "The ship slept with someone 50 m off.");
                Assert.That(stasis.IsInStasis(claimed), Is.True, "The claimed hull stayed awake past the wait.");
            });

            // 80 m off is nobody near, and the wait starts when they leave.
            await Move(pair, viewer, map.MapUid, At(origin, 80f));
            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            Assert.That(stasis.IsAsleep(ship), Is.False, "The ship slept before its wait was over.");
            await server.WaitRunTicks(pair.SecondsToTicks(3f));
            Assert.That(stasis.IsInStasis(ship), Is.True, "A ship with power stayed awake with nobody near.");

            await Move(pair, viewer, map.MapUid, At(origin, 50f));
            await Look(pair);
            Assert.That(stasis.IsAsleep(ship), Is.False, "The ship slept on with someone 50 m off.");

            // Someone aboard gets it back whole within a tick, whatever the budget.
            await Move(pair, viewer, map.MapUid, Far);
            await server.WaitRunTicks(pair.SecondsToTicks(4f));
            Assert.That(stasis.IsInStasis(ship), Is.True, "Precondition: the ship sleeps again.");
            await server.WaitPost(() => stasis.HoldWork = true);
            await Move(pair, viewer, ship, new Vector2(2.5f, 1.5f));
            await Look(pair, 1);
            Assert.That(stasis.IsAsleep(ship), Is.False, "Someone came aboard and the ship slept on.");
        }
        finally
        {
            await Reset(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>At a station only someone within 10 m counts, for the ship docked there and the one docked to it; a loose ship as near to them stays awake.</summary>
    [Test]
    public async Task AShipAtAStationSleepsWithPeoplePassingBy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        var station = new Vector2(0f, 2000f);
        EntityUid berthed = default, tender = default, loose = default;

        // 20 m over the berthed ship and 20 m under the loose one.
        var viewer = await PlanetFixture.AttachViewer(pair, map.MapUid, station + new Vector2(Size * 1.5f, Size + 20f));
        await Enable(pair, 0f);
        await server.WaitPost(() =>
        {
            var hub = BuildHull(pair, map.MapId, station);
            entMan.AddComponent<StationMemberComponent>(hub);
            berthed = BuildShip(pair, map.MapId, station + new Vector2(Size, 0f));
            tender = BuildShip(pair, map.MapId, station + new Vector2(Size * 2f, 0f));
            Dock(entMan, hub, berthed);
            Dock(entMan, berthed, tender);
            loose = BuildShip(pair, map.MapId, station + new Vector2(Size, Size + 40f));
        });

        try
        {
            await Look(pair);
            Assert.Multiple(() =>
            {
                Assert.That(stasis.IsInStasis(berthed), Is.True, "Someone 20 m off kept a ship at a station awake.");
                Assert.That(stasis.IsInStasis(tender), Is.True, "Someone 20 m off kept a ship docked to one at a station awake.");
                Assert.That(stasis.IsAsleep(loose), Is.False, "A ship in open space slept with someone 20 m off.");
            });

            await Move(pair, viewer, map.MapUid, station + new Vector2(Size * 1.5f, Size + 5f));
            await Look(pair);
            Assert.That(stasis.IsAsleep(berthed) || stasis.IsAsleep(tender), Is.False, "The ships slept on with someone 5 m off.");
        }
        finally
        {
            await Reset(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A living NPC crew, running research and a working crypto farm keep an empty ship awake; once the crew is dead and the power off it sleeps.</summary>
    [Test]
    public async Task ACrewOrAMachineAtWorkKeepsAShipAwake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        EntityUid crewed = default, researching = default, mining = default, idle = default, goat = default;
        var machines = new List<EntityUid>();

        EntityUid Machine(string proto, EntityUid ship, Vector2 at)
        {
            var machine = entMan.SpawnAttachedTo(proto, new EntityCoordinates(ship, at));
            WGDockingTubeTest.Power(entMan, machine, true);
            machines.Add(machine);
            return machine;
        }

        await Enable(pair, 0f);
        await server.WaitPost(() =>
        {
            crewed = BuildShip(pair, map.MapId, new Vector2(0f, 1000f));
            goat = entMan.SpawnAttachedTo("MobGoat", new EntityCoordinates(crewed, new Vector2(1.5f, 1.5f)));
            entMan.EnsureComponent<WGCrewComponent>(goat);

            researching = BuildShip(pair, map.MapId, new Vector2(0f, 2000f));
            Machine("ResearchAndDevelopmentServer", researching, new Vector2(1.5f, 1.5f));
            Machine("DatafarmResearch", researching, new Vector2(3.5f, 1.5f));

            mining = BuildShip(pair, map.MapId, new Vector2(0f, 3000f));
            Machine("DatafarmCrypto", mining, new Vector2(1.5f, 1.5f));

            // A research server with nothing feeding it earns nothing.
            idle = BuildShip(pair, map.MapId, new Vector2(0f, 4000f));
            Machine("ResearchAndDevelopmentServer", idle, new Vector2(1.5f, 1.5f));
        });

        try
        {
            await Look(pair);
            Assert.Multiple(() =>
            {
                Assert.That(stasis.IsAsleep(crewed), Is.False, "A ship with an NPC crew slept.");
                Assert.That(stasis.IsAsleep(researching), Is.False, "A ship doing research slept.");
                Assert.That(stasis.IsAsleep(mining), Is.False, "A ship with a crypto farm running slept.");
                Assert.That(stasis.Grids[mining].AtWork, Is.True);
                Assert.That(stasis.IsInStasis(idle), Is.True, "A research server earning nothing kept its ship awake.");
            });

            await server.WaitPost(() =>
            {
                server.System<MobStateSystem>().ChangeMobState(goat, MobState.Dead);
                foreach (var machine in machines)
                {
                    WGDockingTubeTest.Power(entMan, machine, false);
                }
            });
            await Look(pair);
            Assert.Multiple(() =>
            {
                Assert.That(stasis.IsInStasis(crewed), Is.True, "A dead crew kept its ship awake.");
                Assert.That(stasis.IsInStasis(researching), Is.True, "Machines without power kept a research ship awake.");
                Assert.That(stasis.IsInStasis(mining), Is.True, "A farm without power kept its ship awake.");
            });
        }
        finally
        {
            await Reset(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An owner who is connected reads that their ship sleeps, once an hour at most.</summary>
    [Test]
    public async Task OwnersAreToldOnceThatTheirShipSleeps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var map = await pair.CreateTestMap();
        await PlanetFixture.AttachViewer(pair, map.MapUid, Far);
        EntityUid mine = default, other = default;

        await Enable(pair, 0f);
        await server.WaitPost(() =>
        {
            mine = BuildShip(pair, map.MapId, new Vector2(300f, 0f));
            other = BuildShip(pair, map.MapId, new Vector2(600f, 0f));
            entMan.EnsureComponent<WGShipAccessComponent>(mine).OwnerUsers.Add(pair.Player!.UserId);
            entMan.EnsureComponent<WGShipAccessComponent>(other).OwnerUsers.Add(new NetUserId(Guid.NewGuid()));
            var names = entMan.System<MetaDataSystem>();
            names.SetEntityName(mine, "Test Runabout");
            names.SetEntityName(other, "Test Stranger");
        });

        int Told(string ship) => chat.History.Count(line => line.Msg.Channel == ChatChannel.Server && line.Msg.Message.Contains(ship));

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(mine) && stasis.IsInStasis(other), Is.True, "Precondition: both ships sleep.");
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(Told("Test Runabout"), Is.EqualTo(1), "The owner wasn't told that their ship sleeps.");
                Assert.That(Told("Test Stranger"), Is.Zero, "Someone was told about another's ship.");
            });

            await server.WaitPost(() => stasis.Wake(mine, TimeSpan.Zero));
            Assert.That(stasis.IsAsleep(mine), Is.False, "Precondition: the ship woke.");
            await Look(pair);
            Assert.That(stasis.IsInStasis(mine), Is.True, "Precondition: the ship sleeps again.");
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() => Assert.That(Told("Test Runabout"), Is.EqualTo(1), "The owner was told again within the hour."));
        }
        finally
        {
            await Reset(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A refuelling quote finds the generators on a ship in stasis, and an order from a drone console wakes the drone.</summary>
    [Test]
    public async Task ReachingForAShipFromAfarWakesIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        EntityUid ship = default, generator = default, trader = default, drone = default, controller = default;

        await Enable(pair, 0f);
        await server.WaitPost(() =>
        {
            ship = BuildShip(pair, map.MapId, new Vector2(0f, 1000f));
            generator = entMan.SpawnAttachedTo("PortableGeneratorJrPacmanShuttle", new EntityCoordinates(ship, new Vector2(1.5f, 1.5f)));
            trader = entMan.SpawnAttachedTo("WGTraderFuelTechnician", map.GridCoords);

            drone = BuildHull(pair, map.MapId, new Vector2(0f, 2000f));
            controller = entMan.SpawnAttachedTo("DroneController", new EntityCoordinates(drone, new Vector2(1.5f, 1.5f)));
        });

        try
        {
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(ship) && Paused(entMan, generator), Is.True, "Precondition: the ship sleeps.");
                var lines = server.System<TraderRefuelSystem>().GetQuote((trader, entMan.GetComponent<TraderRefuelComponent>(trader)), ship, out _);
                Assert.That(lines.Select(line => line.Generator), Is.EqualTo(new[] { generator }), "The trader found no generator on a ship in stasis.");
                Assert.That(stasis.IsAsleep(ship), Is.False, "The ship would be filled in its sleep.");

                Assert.That(stasis.IsInStasis(drone) && Paused(entMan, controller), Is.True, "Precondition: the drone sleeps.");
                var order = new NetworkPayload
                {
                    [DeviceNetworkConstants.Command] = DroneConsoleConstants.CommandMove,
                    [DroneConsoleConstants.TargetCoords] = new EntityCoordinates(map.MapUid, Vector2.Zero),
                };
                entMan.EventBus.RaiseLocalEvent(controller, new DeviceNetworkPacketEvent(0, null, 0, string.Empty, trader, order));
                Assert.That(stasis.IsAsleep(drone), Is.False, "The drone slept through its order.");
            });
        }
        finally
        {
            await Reset(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Turns stasis on with a wait of its own for owned ships and none for anything else; NPCs stay put.</summary>
    private static async Task Enable(TestPair pair, float wait)
    {
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CCVars.NPCEnabled, false);
            cfg.SetCVar(WGStasisCVars.Idle, 0f);
            cfg.SetCVar(WGStasisCVars.PlayerIdle, wait);
            cfg.SetCVar(WGStasisCVars.Budget, 1000f);
            cfg.SetCVar(WGStasisCVars.Enabled, true);
        });
    }

    private static async Task Reset(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.System<WGGridStasisSystem>().HoldWork = false;
            pair.Server.CfgMan.SetCVar(WGStasisCVars.PlayerIdle, WGStasisCVars.PlayerIdle.DefaultValue);
            pair.Server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
        });
    }

    /// <summary>Has the system look at every grid a few times, a tick apart: enough to notice, idle and pause.</summary>
    private static async Task Look(TestPair pair, int times = 3)
    {
        var stasis = pair.Server.System<WGGridStasisSystem>();
        for (var i = 0; i < times; i++)
        {
            await pair.Server.WaitPost(stasis.EvaluateNow);
            await pair.Server.WaitRunTicks(1);
        }
    }

    /// <summary>A hull with a deed out for it; call on the server thread.</summary>
    private static EntityUid BuildShip(TestPair pair, MapId mapId, Vector2 position)
    {
        var hull = BuildHull(pair, mapId, position);
        pair.Server.EntMan.AddComponent<ShuttleDeedComponent>(hull);
        return hull;
    }

    private static EntityUid BuildHull(TestPair pair, MapId mapId, Vector2 position)
    {
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(mapId);
        pair.Server.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
            tiles.Add((new Vector2i(x, y), pair.TestMap!.Tile.Tile));

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        return grid.Owner;
    }

    /// <summary>Docks two hulls side by side through a port on each.</summary>
    private static void Dock(IEntityManager entMan, EntityUid a, EntityUid b)
    {
        var portA = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(a, new Vector2(4.5f, 0.5f)));
        var portB = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(b, new Vector2(0.5f, 0.5f)));
        entMan.System<DockingSystem>().Dock((portA, entMan.GetComponent<DockingComponent>(portA)),
            (portB, entMan.GetComponent<DockingComponent>(portB)));
    }

    /// <summary>A spot level with a hull's middle, <paramref name="distance"/> metres off its right edge.</summary>
    private static Vector2 At(Vector2 origin, float distance)
    {
        return origin + new Vector2(Size + distance, Size / 2f);
    }

    private static async Task Move(TestPair pair, EntityUid viewer, EntityUid parent, Vector2 position)
    {
        await pair.Server.WaitPost(() =>
            pair.Server.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(parent, position)));
    }

    private static bool Paused(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPaused;
    }
}
