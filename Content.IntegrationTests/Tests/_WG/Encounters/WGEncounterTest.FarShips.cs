#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Remade.Sector;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Encounters;

public sealed partial class WGEncounterTest
{
    [TestPrototypes]
    private const string FarShipsPrototypes = @"
- type: wgEncounter
  id: WGTestFarIdler
  name: wg-encounter-name-convoy
  start: Manual
  ships:
  - key: ship
    vessel: WGDredger
    side: freight
    company: PDV
";

    /// <summary>Lets ships NPCs fly sleep a second after everyone has left them, and puts stasis back after.</summary>
    private async Task WithStasis(Func<Task> body)
    {
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() =>
        {
            config.SetCVar(WGStasisCVars.NpcShips, true);
            config.SetCVar(WGStasisCVars.FarIdle, 1f);
            config.SetCVar(WGStasisCVars.Budget, 1000f);
            config.SetCVar(WGStasisCVars.Enabled, true);
        });
        try
        {
            await body();
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                config.SetCVar(WGStasisCVars.Enabled, WGStasisCVars.Enabled.DefaultValue);
                config.SetCVar(WGStasisCVars.Budget, WGStasisCVars.Budget.DefaultValue);
                config.SetCVar(WGStasisCVars.FarIdle, WGStasisCVars.FarIdle.DefaultValue);
                config.SetCVar(WGStasisCVars.NpcShips, WGStasisCVars.NpcShips.DefaultValue);
            });
        }
    }

    /// <summary>A bare hull in open space with nobody aboard; the caller deletes it.</summary>
    private EntityUid EmptyHull(Vector2 at)
    {
        var maps = Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(MapData.MapId);
        maps.SetTile(grid, Vector2i.Zero, new Tile(1));
        Server.System<SharedTransformSystem>().SetMapCoordinates(grid.Owner, new MapCoordinates(at, MapData.MapId));
        return grid.Owner;
    }

    private Vector2 PositionOf(EntityUid uid) => Server.System<SharedTransformSystem>().GetWorldPosition(uid);

    /// <summary>Past the next 5 s poll, at which an encounter takes stock of its ships.</summary>
    private Task RunPoll() => RunTicks(60 * 6);

    /// <summary>
    /// A ship that was hit can't go back to simulation. Left alone it sleeps where it is, out of the scheduler's counts,
    /// and wakes as the same ship with its crew once a player comes back. An untouched one flies on until it is far
    /// enough from everyone to be simulated.
    /// </summary>
    [Test]
    public async Task AShipThatWasShotSleepsWhereItIsUntilAPlayerComes()
    {
        await WithStasis(() => WithSimulation(async () =>
        {
            var encounters = Server.System<WGEncounterSystem>();
            var scheduler = Server.System<WGEncounterSchedulerSystem>();
            var stasis = Server.System<WGGridStasisSystem>();
            var at = new Vector2(30000, 20000);
            EntityUid encounter = default, hull = default, attacker = default;
            int active = 0, cost = 0, fights = 0;
            await Server.WaitPost(() =>
            {
                active = encounters.ActiveCount();
                cost = encounters.ActiveCost();
                fights = scheduler.Fights();
                MovePlayer(at + new Vector2(0f, 1500f));
                encounter = SpawnBountyEncounter("WGTestSimHauler", at);
            });
            await Until(() => !Ship(encounter).Virtual && !Ship(encounter).Building, 30, "The hauler near the player is spawned.");
            await RunPoll();

            // Out of far range, and not yet where it would be simulated.
            await Server.WaitPost(() =>
            {
                hull = Ship(encounter).Grid;
                MovePlayer(PositionOf(hull) + new Vector2(0f, 4200f));
            });
            await RunPoll();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Ship(encounter).Grid, Is.EqualTo(hull), "Precondition: it is still real.");
                Assert.That(stasis.IsInStasis(hull), Is.False, "An untouched ship, soon to be simulated, flies on.");
                Assert.That(encounters.ActiveCount(), Is.EqualTo(active + 1));

                // With stasis on the hit would keep it awake for two minutes first.
                var config = Server.ResolveDependency<IConfigurationManager>();
                config.SetCVar(WGStasisCVars.Enabled, false);
                attacker = EmptyHull(PositionOf(hull) + new Vector2(2000f, 0f));
                var hit = new WGCrewHullHitEvent(hull, attacker);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref hit);
                config.SetCVar(WGStasisCVars.Enabled, true);
                Assert.That(Ship(encounter).LastFoughtPlayers, Is.Null, "A hit from a ship with nobody aboard is no fight with players.");
            });

            await Until(() => stasis.IsFarAsleep(hull), 30, "Shot and left alone, it sleeps.");
            await Server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(Ship(encounter).Virtual, Is.False, "It stays real.");
                    Assert.That(SEntMan.GetComponent<WGEncounterComponent>(encounter).Resolution, Is.Null, "The encounter runs on.");
                    Assert.That(encounters.ActiveCount(), Is.EqualTo(active), "Asleep, it leaves room for another encounter.");
                    Assert.That(encounters.ActiveCost(), Is.EqualTo(cost), "Asleep, it costs the scheduler nothing.");
                    Assert.That(scheduler.Fights(), Is.EqualTo(fights), "Asleep, it is in no fight.");
                });
                MovePlayer(PositionOf(hull) + new Vector2(0f, 1500f));
            });

            await Until(() => stasis.Grids[hull].State == WGGridStasisState.Awake, 10, "A player coming back wakes it.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(Ship(encounter).Grid, Is.EqualTo(hull), "It is the same ship.");
                Assert.That(encounters.HasLivingCrew(Ship(encounter), anywhere: true), Is.True, "Its crew is still aboard.");
                Assert.That(encounters.ActiveCount(), Is.EqualTo(active + 1), "Awake, it counts again.");
                encounters.End(encounter);
                SEntMan.DeleteEntity(attacker);
                MovePlayer(Vector2.Zero);
            });
        }));
    }

    /// <summary>
    /// With nobody near, a ship flies on after a fight with players, with goods for a station, kept or ordered about by
    /// an admin, or sent after people. Otherwise it sleeps, and its encounter ends after a while unless whoever runs it
    /// keeps it.
    /// </summary>
    [Test]
    public async Task AShipWithBusinessFliesOnWithNobodyNear()
    {
        await WithStasis(async () =>
        {
            var config = Server.ResolveDependency<IConfigurationManager>();
            var timing = Server.ResolveDependency<IGameTiming>();
            var encounters = Server.System<WGEncounterSystem>();
            var stasis = Server.System<WGGridStasisSystem>();
            EntityUid encounter = default;
            WGEncounterComponent comp = default!;
            WGEncounterShipState ship = default!;
            await Server.WaitAssertion(() =>
            {
                config.SetCVar(EncountersCVars.Simulate, false);
                MovePlayer(new Vector2(0.5f));
                Assert.That(SEntMan.GetComponent<TransformComponent>(SPlayer).GridUid, Is.EqualTo(MapData.Grid.Owner), "Precondition: the player is aboard the test grid.");
                encounter = SpawnBountyEncounter("WGTestSimHauler", new Vector2(30000, 10000));
                comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
                ship = comp.Ships["ship"];
            });
            await Until(() => stasis.IsFarAsleep(ship.Grid), 30, "With nothing to do it sleeps.");

            try
            {
                await KeepsFlying("After a fight with players", () => ship.LastFoughtPlayers = timing.CurTime, () => ship.LastFoughtPlayers = null);
                await KeepsFlying("Kept by an admin", () => comp.Pinned = true, () => comp.Pinned = false);

                // A run that was shot at sleeps until the fight is long over.
                await KeepsFlying("With goods for a station", () =>
                {
                    comp.Manifest = "WGManifestGeneral";
                    comp.Stops.Add(MapData.Grid);
                }, () => ship.LastFought = timing.CurTime);
                await KeepsFlying("With goods for a station, its fight over", () => ship.LastFought = null, () =>
                {
                    comp.Manifest = null;
                    comp.Stops.Clear();
                });

                await KeepsFlying("Called by an admin", () =>
                {
                    var here = new MapCoordinates(PositionOf(ship.Grid) + new Vector2(3000f, 0f), MapData.MapId);
                    Assert.That(encounters.AdminOrder((encounter, comp), "ship", WGEncounterAdminOrder.ComeToMe, null, here), Is.Null);
                }, () => Assert.That(encounters.AdminOrder((encounter, comp), "ship", WGEncounterAdminOrder.Hold, null, null), Is.Null));

                await KeepsFlying("Sent after people", () => Order(new WGCrewObjective
                {
                    Kind = WGCrewObjectiveKind.Follow, Target = SEntMan.GetNetEntity(MapData.Grid), Range = 300f,
                }), () => Order(new WGCrewObjective { Kind = WGCrewObjectiveKind.Hold }));

                // A site waits to be found, however long its hull has slept.
                await Server.WaitPost(() =>
                {
                    config.SetCVar(EncountersCVars.SleepMinutes, 0.05f);
                    comp.Expires = timing.CurTime + TimeSpan.FromHours(1);
                    SEntMan.AddComponent<WGRemadeSiteComponent>(encounter);
                });
                await RunPoll();
                await RunPoll();
                await Server.WaitAssertion(() =>
                {
                    Assert.That(comp.Resolution, Is.Null, "An encounter that is to be kept was ended for having slept.");
                    SEntMan.RemoveComponent<WGRemadeSiteComponent>(encounter);
                });
                await Until(() => comp.Resolution == WGEncounterResolution.Ended, 15, "An encounter asleep for long is ended.");
            }
            finally
            {
                await Server.WaitPost(() =>
                {
                    config.SetCVar(EncountersCVars.SleepMinutes, EncountersCVars.SleepMinutes.DefaultValue);
                    encounters.End(encounter);
                });
            }

            return;

            void Order(WGCrewObjective order)
            {
                Assert.That(encounters.SetOrders(encounter, "ship", new List<WGCrewObjective> { order }), Is.True);
            }

            async Task KeepsFlying(string when, Action begin, Action end)
            {
                await Server.WaitAssertion(begin);
                await Until(() => stasis.Grids[ship.Grid].State == WGGridStasisState.Awake, 15, $"{when} it wakes.");
                await RunTicks(60 * 4);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(stasis.IsInStasis(ship.Grid), Is.False, $"{when} it flies on.");
                    end();
                });
                await Until(() => stasis.IsFarAsleep(ship.Grid), 15, $"{when}, and that over, it sleeps again.");
            }
        });
    }

    /// <summary>
    /// A ship carries out an admin's orders with nobody near, from the encounter window or Crew Setup, until it is given
    /// orders of its own. Told to resume with none of its own, it stays on the admin's.
    /// </summary>
    [Test]
    public async Task AnAdminsOrdersAreCarriedOutWithNobodyNear()
    {
        EntityUid encounter = default;
        await Server.WaitPost(() => encounter = SpawnBountyEncounter("WGTestFarIdler", new Vector2(30000, -10000)));
        await Until(() => !Ship(encounter).Virtual && !Ship(encounter).Building, 30, "The ship is spawned.");

        await Server.WaitAssertion(() =>
        {
            var encounters = Server.System<WGEncounterSystem>();
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            var ship = comp.Ships["ship"];
            var away = PositionOf(ship.Grid) + new Vector2(20000f, 0f);
            var goTo = new WGCrewObjective { Kind = WGCrewObjectiveKind.GoTo, Position = away, Range = 300f };
            Assert.That(FliesOn(), Is.False, "Precondition: with nothing to do it may sleep.");

            Assert.Multiple(() =>
            {
                Window(WGEncounterAdminOrder.ComeToMe);
                Assert.That(FliesOn(), Is.True, "Called by an admin it may sleep on its way.");
                Assert.That(encounters.SetOrders((encounter, comp), "ship", new List<WGCrewObjective> { goTo }), Is.True);
                Assert.That(FliesOn(), Is.False, "On orders of its own it still counts as on an admin's.");

                Window(WGEncounterAdminOrder.ComeToMe);
                Window(WGEncounterAdminOrder.Resume);
                Assert.That(FliesOn(), Is.True, "With no orders of its own to resume, it may sleep on its way to the admin.");
                Window(WGEncounterAdminOrder.Hold);
                Assert.That(FliesOn(), Is.False, "Told to hold it flies on.");

                CrewSetup(new WGCrewSetupRequest { Action = WGCrewSetupAction.Objectives, Objectives = { goTo } });
                Assert.That(FliesOn(), Is.True, "Given objectives in Crew Setup it may sleep on its way.");
                Window(WGEncounterAdminOrder.Hold);
                CrewSetup(new WGCrewSetupRequest { Action = WGCrewSetupAction.Orders, Mission = { Order = WGPilotOrder.GoTo, Destination = away } });
                Assert.That(FliesOn(), Is.True, "Sent off at once in Crew Setup it may sleep on its way.");
                CrewSetup(new WGCrewSetupRequest { Action = WGCrewSetupAction.Orders, Mission = { Order = WGPilotOrder.Hold } });
                Assert.That(FliesOn(), Is.False, "Told to hold in Crew Setup it flies on.");
            });
            encounters.End(encounter);
            return;

            bool FliesOn()
            {
                var ev = new WGFarShipEvent(ship.Grid);
                SEntMan.EventBus.RaiseLocalEvent(ship.Grid, ref ev, true);
                return ev.FliesOn;
            }

            void Window(WGEncounterAdminOrder order)
            {
                Assert.That(encounters.AdminOrder((encounter, comp), "ship", order, null, new MapCoordinates(away, MapData.MapId)), Is.Null);
            }

            void CrewSetup(WGCrewSetupRequest request)
            {
                request.Grid = SEntMan.GetNetEntity(ship.Grid);
                request.Mission.Group = ship.Group;
                Assert.That(Server.System<WGCrewSetupSystem>().Handle(request, ServerSession)?.Message, Is.Empty);
            }
        });
    }

    /// <summary>
    /// The ships of one encounter stay awake together: an escort keeps up with a lead that has gone back to simulation,
    /// and a ship 10 km off flies on while a player is near the other. Once both are left alone both sleep.
    /// </summary>
    [Test]
    public async Task ShipsOfOneEncounterStayAwakeTogether()
    {
        await WithStasis(() => WithSimulation(async () =>
        {
            var encounters = Server.System<WGEncounterSystem>();
            var stasis = Server.System<WGGridStasisSystem>();
            var at = new Vector2(-30000, 10000);
            EntityUid encounter = default;
            WGEncounterShipState lead = default!, wing = default!;
            await Server.WaitPost(() =>
            {
                MovePlayer(at + new Vector2(0f, 1500f));
                encounter = SpawnBountyEncounter("WGTestSimPair", at);
                var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
                lead = comp.Ships["lead"];
                wing = comp.Ships["wing"];
            });
            await Until(() => !lead.Virtual && !lead.Building && !wing.Virtual && !wing.Building, 40, "Both are spawned near the player.");
            await RunPoll();

            await Server.WaitAssertion(() =>
            {
                // Else the encounter is over once the lead gets where it is going.
                Assert.That(encounters.SetOrders(encounter, "lead", new List<WGCrewObjective> { new() { Kind = WGCrewObjectiveKind.Hold } }), Is.True);
                wing.Touched = true;
                MovePlayer(Vector2.Zero);
            });
            var slept = false;
            await Until(() =>
            {
                slept |= stasis.IsInStasis(wing.Grid);
                return lead.Virtual;
            }, 30, "The untouched lead goes back to simulation.");
            await RunPoll();
            await Server.WaitAssertion(() =>
            {
                Assert.That(wing.Virtual, Is.False, "Precondition: the wing is still real.");
                Assert.That(slept || stasis.IsInStasis(wing.Grid), Is.False, "The wing keeps up with its lead, before and after that one is simulated.");
                MovePlayer(PositionOf(lead.Grid) + new Vector2(0f, 1500f));
            });
            await Until(() => !lead.Virtual && !lead.Building, 30, "The lead is spawned again for the player.");

            await Server.WaitPost(() =>
            {
                lead.Touched = true;
                Server.System<SharedTransformSystem>().SetMapCoordinates(wing.Grid,
                    new MapCoordinates(PositionOf(lead.Grid) + new Vector2(10000f, 0f), MapData.MapId));
            });
            await RunPoll();
            await Server.WaitAssertion(() =>
            {
                Assert.That((PositionOf(wing.Grid) - PositionOf(SPlayer)).Length(), Is.GreaterThan(5000f), "Precondition: the player is far from the wing.");
                Assert.That(stasis.IsInStasis(wing.Grid), Is.False, "The wing flies on while a player is near its lead.");
                MovePlayer(Vector2.Zero);
            });
            await Until(() => stasis.IsFarAsleep(lead.Grid) && stasis.IsFarAsleep(wing.Grid), 30, "Left alone, both sleep.");
            await Server.WaitPost(() => encounters.End(encounter));
        }));
    }
}
