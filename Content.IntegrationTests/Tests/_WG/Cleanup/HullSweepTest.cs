#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.IntegrationTests.Tests._WG.TractorBeam;
using Content.Server._Mono.Cleanup;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.StationEvents.Components;
using Content.Server._WG.Administration.Systems;
using Content.Server._WG.Cleanup;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Companies;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.EngineCompat;
using Content.Server._WG.ShipAccess;
using Content.Server._WG.TractorBeam;
using Content.Server.Construction;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Goobstation.Construction;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Cleanup;
using Content.Shared._WG.Companies;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.TractorBeam;
using Content.Shared.CCVar;
using Content.Shared.Construction.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking.Components;
using Content.Shared.Interaction;
using Content.Shared.RCD;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems;
using Content.Shared.Shuttles.Events;
using Robust.Shared;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>A wreck that has slept long enough and is nobody's goes; one anybody could have a claim to stays.</summary>
[TestFixture]
[TestOf(typeof(WGHullSweepSystem))]
public sealed class HullSweepTest
{
    [Test]
    public async Task OnlyAHullThatIsNobodysGoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var sweep = server.System<WGHullSweepSystem>();
        EntityUid played = default;
        var map = await pair.CreateTestMap();
        var swept = sweep.Swept;
        EntityUid nobodys = default, touched = default, deeded = default, registered = default, bought = default, docked = default, dockedTo = default;

        await server.WaitPost(() =>
        {
            TurnOnStasis(pair);

            nobodys = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            registered = BuildHull(pair, map.MapId, new Vector2(1800f, 0f), out _);
            server.System<WGShipAccessServerSystem>().SetupRegisteredShip(registered, "Test", new[] { new NetUserId(Guid.NewGuid()) });
            touched = BuildHull(pair, map.MapId, new Vector2(600f, 0f), out _);
            entMan.EnsureComponent<WGHullTouchedComponent>(touched);
            deeded = BuildHull(pair, map.MapId, new Vector2(900f, 0f), out _);
            entMan.EnsureComponent<ShuttleDeedComponent>(deeded);
            bought = BuildHull(pair, map.MapId, new Vector2(1200f, 0f), out var item);
            entMan.EnsureComponent<VendingMachinePurchaseComponent>(item);
            played = BuildHull(pair, map.MapId, new Vector2(2100f, 0f), out var body);
            entMan.EnsureComponent<WGPlayedBodyComponent>(body);

            // Two wrecks docked to each other, which nobody brought together.
            docked = BuildHull(pair, map.MapId, new Vector2(1500f, 0f), out _);
            dockedTo = BuildHull(pair, map.MapId, new Vector2(1505f, 0f), out _);
            DockHulls(entMan, docked, dockedTo);
        });

        try
        {
            await FallAsleep(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(nobodys), Is.True, "Precondition: the wreck is asleep.");
                Assert.That(stasis.IsInStasis(registered), Is.True, "Precondition: the registered hull is asleep.");
                Assert.That(stasis.IsInStasis(docked) && stasis.IsInStasis(dockedTo), Is.True, "Precondition: the docked wrecks are asleep.");
                Assert.That(stasis.IsInStasis(touched), Is.True, "Precondition: the hull a player had been at is asleep.");
                Assert.That(stasis.IsInStasis(deeded), Is.True, "Precondition: the deeded hull is asleep.");
                Assert.That(stasis.IsInStasis(bought), Is.True, "Precondition: the hull with something bought aboard is asleep.");
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(docked), Is.False, "Two wrecks docking marked one of them.");
            });

            // Off, it takes nothing.
            await server.WaitPost(sweep.SweepNow);
            await server.WaitRunTicks(pair.SecondsToTicks(2f));
            await server.WaitAssertion(() => Assert.That(entMan.Deleted(nobodys), Is.False, "A hull went with the sweep off."));

            // A second asleep is long enough now. A dry run lists what would go and deletes nothing.
            await server.WaitPost(() =>
            {
                Assert.That(server.CfgMan.GetCVar(WGCleanupCVars.HullSweepDryRun), Is.True, "The sweep doesn't start as a dry run.");
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, 1f / 60f);
                sweep.SweepNow();
            });
            await server.WaitRunTicks(30);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.Deleted(nobodys), Is.False, "A dry run deleted a hull.");
                    Assert.That(sweep.Swept, Is.EqualTo(swept), "A dry run counted a hull as deleted.");
                    Assert.That(sweep.WouldSweep.Keys, Is.EquivalentTo(new[] { nobodys }), "The dry run listed the wrong hulls.");
                });
            });

            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepDryRun, false);
                sweep.SweepNow();
            });

            for (var tick = 0; tick < 300 && !entMan.Deleted(nobodys); tick++)
            {
                await server.WaitRunTicks(1);
            }

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.Deleted(nobodys), Is.True, "A wreck that is nobody's was kept.");
                    Assert.That(entMan.Deleted(touched), Is.False, "A hull a player had been at was deleted.");
                    Assert.That(entMan.Deleted(deeded), Is.False, "A deeded hull was deleted.");
                    Assert.That(entMan.Deleted(registered), Is.False, "A hull registered to an account was deleted.");
                    Assert.That(entMan.Deleted(bought), Is.False, "A hull with something bought aboard was deleted.");
                    Assert.That(entMan.Deleted(played), Is.False, "A hull with a body aboard that a player had been in was deleted.");
                    Assert.That(entMan.Deleted(docked) || entMan.Deleted(dockedTo), Is.False, "A docked hull was deleted.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Somebody within range keeps a hull, and its whole wait has to pass again after they were seen there.</summary>
    [Test]
    public async Task SomebodyInRangeStartsTheWaitAgain()
    {
        const float wait = 4f;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var sweep = server.System<WGHullSweepSystem>();
        var map = await pair.CreateTestMap();
        EntityUid hull = default;

        await server.WaitPost(() =>
        {
            TurnOnStasis(pair);
            hull = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
        });

        // Too far off to keep it awake, and well within the sweep's range.
        var viewer = await Planets.PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(700f, 0f));

        try
        {
            await FallAsleep(pair);
            await server.WaitAssertion(() => Assert.That(stasis.IsInStasis(hull), Is.True, "Precondition: the wreck is asleep."));

            // Asleep for longer than the wait before the sweep is turned on, so it is due at once.
            await pair.RunTicksSync(pair.SecondsToTicks(wait + 1f));
            await server.WaitPost(() => server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, wait / 60f));
            await Sweep();
            Assert.That(sweep.WouldSweep.ContainsKey(hull), Is.False, "A hull with somebody in range was listed.");

            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                entMan.DeleteEntity(viewer);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1f));
            await Sweep();
            Assert.That(sweep.WouldSweep.ContainsKey(hull), Is.False, "The hull was judged again as soon as they had left.");

            await pair.RunTicksSync(pair.SecondsToTicks(wait));
            await Sweep();
            Assert.That(sweep.WouldSweep.ContainsKey(hull), Is.True, "The hull wasn't judged again after its whole wait.");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
        return;

        async Task Sweep()
        {
            await server.WaitPost(sweep.SweepNow);
            await pair.RunTicksSync(10);
        }
    }

    /// <summary>
    /// A hull a player has only been at goes once it has slept for longer than one nobody has been at, or never with that
    /// wait at 0. One somebody made or built on never goes.
    /// </summary>
    [TestCase(6f, true)]
    [TestCase(0f, false)]
    public async Task AVisitedHullGoesAfterALongerWait(float visitWait, bool goes)
    {
        const float wait = 1f;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var sweep = server.System<WGHullSweepSystem>();
        var map = await pair.CreateTestMap();
        EntityUid visited = default, lasting = default;

        await server.WaitPost(() =>
        {
            TurnOnStasis(pair);
            visited = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            sweep.MarkTouched(visited);
            lasting = BuildHull(pair, map.MapId, new Vector2(600f, 0f), out _);
            sweep.MarkTouched(lasting, lasting: true);
        });

        try
        {
            await FallAsleep(pair);
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, wait / 60f);
                server.CfgMan.SetCVar(WGFloorCleanupCVars.HullVisitMinutes, visitWait / 60f);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(wait + 1f));
            await Sweep();
            Assert.That(sweep.WouldSweep, Is.Empty, "A hull a player had been at went as soon as one nobody had been at.");

            await server.WaitRunTicks(pair.SecondsToTicks(6f));
            await Sweep();
            Assert.That(sweep.WouldSweep.Keys, Is.EquivalentTo(goes ? new[] { visited } : Array.Empty<EntityUid>()));
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
        return;

        async Task Sweep()
        {
            await server.WaitPost(sweep.SweepNow);
            await server.WaitRunTicks(10);
        }
    }

    /// <summary>What a contract, an event or an encounter brought goes like any other wreck once that is over, and not before.</summary>
    [Test]
    public async Task WhatAContractOrEventLeftGoesOnceItIsOver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var sweep = server.System<WGHullSweepSystem>();
        var map = await pair.CreateTestMap();
        EntityUid wanted = default, finished = default, running = default, ended = default, fighting = default, beaten = default;
        var rules = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            TurnOnStasis(pair);
            server.CfgMan.SetCVar(WGStasisCVars.NpcShips, true);

            wanted = Hull(300f);
            entMan.AddComponent<WGContractWreckComponent>(wanted);
            entMan.AddComponent<CleanupImmuneComponent>(wanted);
            finished = Hull(600f);
            entMan.AddComponent<WGContractWreckComponent>(finished);

            running = Hull(900f);
            Event(running);
            ended = Hull(1200f);
            entMan.AddComponent<EndedGameRuleComponent>(Event(ended));

            fighting = Hull(1500f);
            entMan.AddComponent<WGEncounterGridComponent>(fighting).Encounter = rules[0];
            beaten = Hull(1800f);
            entMan.AddComponent<WGEncounterGridComponent>(beaten);
        });

        try
        {
            await FallAsleep(pair);
            await server.WaitRunTicks(pair.SecondsToTicks(2f));
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, 1f / 60f);
                sweep.SweepNow();
            });
            await server.WaitRunTicks(30);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(sweep.WouldSweep.Keys, Has.No.Member(wanted), "The wreck of a contract under way would go.");
                    Assert.That(sweep.WouldSweep.Keys, Has.Member(finished), "The wreck a finished contract left behind stays.");
                    Assert.That(sweep.WouldSweep.Keys, Has.No.Member(running), "A hull of a running event would go.");
                    Assert.That(sweep.WouldSweep.Keys, Has.Member(ended), "A hull left from an ended event stays.");
                    Assert.That(sweep.WouldSweep.Keys, Has.No.Member(fighting), "A ship of a running encounter would go.");
                    Assert.That(sweep.WouldSweep.Keys, Has.Member(beaten), "A ship left from an encounter that is over stays.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGStasisCVars.NpcShips, WGStasisCVars.NpcShips.DefaultValue);
                server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
                foreach (var rule in rules)
                {
                    entMan.DeleteEntity(rule);
                }
            });
        }

        await pair.CleanReturnAsync();
        return;

        EntityUid Hull(float x) => BuildHull(pair, map.MapId, new Vector2(x, 0f), out _);

        EntityUid Event(EntityUid hull)
        {
            var rule = entMan.Spawn(null, MapCoordinates.Nullspace);
            rules.Add(rule);
#pragma warning disable RA0002
            entMan.AddComponent<BluespaceErrorRuleComponent>(rule).GridsUid.Add(hull);
#pragma warning restore RA0002
            return rule;
        }
    }

    /// <summary>
    /// A hull a player bolts something down on, unpacks a flatpack on or comes into the round on is kept for good. Nothing an
    /// NPC does counts, nor does an item a player makes there.
    /// </summary>
    [Test]
    public async Task AHullAPlayerMadeTheirsIsKeptForGood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid home = default;
        await server.WaitPost(() => home = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _));
        var player = await Planets.PlanetFixture.AttachViewer(pair, home, new Vector2(1.5f, 1.5f));

        await server.WaitAssertion(() =>
        {
            var npcs = BuildHull(pair, map.MapId, new Vector2(600f, 0f), out _);
            var built = new WGBuiltOnEvent(entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(npcs, new Vector2(1.5f, 1.5f))));
            entMan.EventBus.RaiseLocalEvent(npcs, ref built);

            var workshop = BuildHull(pair, map.MapId, new Vector2(900f, 0f), out var item);
            var crafted = new ConstructedEvent(item);
            entMan.EventBus.RaiseLocalEvent(player, ref crafted);

            var bolted = BuildHull(pair, map.MapId, new Vector2(1500f, 0f), out var machine);
            entMan.EnsureComponent<AnchorableComponent>(machine);
            entMan.EventBus.RaiseLocalEvent(machine, new UserAnchoredEvent(player, player));

            var unpacked = BuildHull(pair, map.MapId, new Vector2(1800f, 0f), out var flatpack);
            entMan.EnsureComponent<FlatpackComponent>(flatpack);
            var made = new WGFlatpackUnpackedEvent(flatpack);
            entMan.EventBus.RaiseLocalEvent(flatpack, ref made);

            Assert.Multiple(() =>
            {
                Assert.That(IsLasting(entMan, home), Is.True, "The hull a player came into the round on isn't kept.");
                Assert.That(IsLasting(entMan, bolted), Is.True, "A hull a player bolted something down on isn't kept.");
                Assert.That(IsLasting(entMan, unpacked), Is.True, "A hull a flatpack was unpacked on isn't kept.");
                Assert.That(IsLasting(entMan, npcs), Is.Null, "An NPC's building marked a hull.");
                Assert.That(IsLasting(entMan, workshop), Is.Null, "An item a player made marked a hull.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A hull is kept for good once something a player puts up stands on it, whether by hand, with an RCD, with a ship repair
    /// tool or from the construction menu. Where it is refused they have only been there.
    /// </summary>
    [Test]
    public async Task WhatAPlayerPutsUpKeepsAHull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hulls = 0;
        EntityUid home = default;
        await server.WaitPost(() => home = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _));
        var player = await Planets.PlanetFixture.AttachViewer(pair, home, new Vector2(1.5f, 1.5f));
        await server.WaitPost(() => server.System<SharedGodmodeSystem>().EnableGodmode(player));

        // Where a wall stands, and where nothing does.
        var taken = new Vector2(4.5f, 4.5f);
        var free = new Vector2(3.5f, 4.5f);
        var kept = new Dictionary<string, bool?>
        {
            { "a floor tile", await On(hull => Use("FloorTileItemSteel", hull)) },
            { "a cable", await On(hull => Use("CableApcStack1", hull)) },
            { "a carpet", await On(hull => Use("FloorCarpetItemRed", hull)) },
            { "a floor tile with an RCD", await On(hull => UseRcd("FloorSteel", hull)) },
            { "the hull's own wall with a repair tool", await On(Repair) },
            { "a girder", await On(hull => StartGirder(hull, free)) },
        };
        var refused = new Dictionary<string, bool?>
        {
            { "a second cable", await On(hull =>
                {
                    entMan.SpawnAttachedTo("CableApcExtension", new EntityCoordinates(hull, free));
                    Use("CableApcStack1", hull);
                }) },
            { "the same tile with an RCD", await On(hull => UseRcd("Plating", hull)) },
            { "a girder in a wall", await On(hull => StartGirder(hull, taken)) },
        };

        Assert.Multiple(() =>
        {
            Assert.That(kept.Where(entry => entry.Value != true).Select(entry => entry.Key), Is.Empty, "The hull isn't kept after putting up");
            Assert.That(refused.Where(entry => entry.Value == true).Select(entry => entry.Key), Is.Empty, "The hull is kept though it was refused");
        });

        await pair.CleanReturnAsync();
        return;

        // Has the player stand on a hull of its own and do something there. Whether that hull is kept for good after.
        async Task<bool?> On(Action<EntityUid> act)
        {
            EntityUid hull = default;
            await server.WaitPost(() =>
            {
                hull = BuildHull(pair, map.MapId, new Vector2(600f + 300f * hulls++, 0f), out _);
                server.System<SharedTransformSystem>().SetCoordinates(player, new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
                act(hull);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            return IsLasting(entMan, hull);
        }

        void Use(string proto, EntityUid hull)
        {
            var item = entMan.SpawnAttachedTo(proto, new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
            entMan.EventBus.RaiseLocalEvent(item, new AfterInteractEvent(player, item, null, new EntityCoordinates(hull, free), true));
        }

        void UseRcd(ProtoId<RCDPrototype> build, EntityUid hull)
        {
            var rcd = entMan.SpawnAttachedTo("RCD", new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
            var comp = entMan.GetComponent<RCDComponent>(rcd);

            // Write-protected outside RCDSystem; a player sets it from the menu.
            typeof(RCDComponent).GetProperty(nameof(RCDComponent.ProtoId))!.SetValue(comp, build);
            server.System<RCDSystem>().UpdateCachedPrototype(rcd, comp);
            entMan.EventBus.RaiseLocalEvent(rcd, new AfterInteractEvent(player, rcd, null, new EntityCoordinates(hull, free), true));
        }

        // Puts back the wall the hull had.
        void Repair(EntityUid hull)
        {
            server.System<ShipRepairSystem>().GenerateRepairData(hull);
            var grid = entMan.GetComponent<MapGridComponent>(hull);
            foreach (var wall in server.System<SharedMapSystem>().GetAnchoredEntities(hull, grid, taken.Floored()).ToList())
            {
                entMan.DeleteEntity(wall);
            }

            var tool = entMan.SpawnAttachedTo("ShipRepairDevice", new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
            entMan.GetComponent<ShipRepairToolComponent>(tool).RepairTimeMultiplier = 0.03f;
            entMan.EventBus.RaiseLocalEvent(tool, new AfterInteractEvent(player, tool, null, new EntityCoordinates(hull, taken), true));
        }

        void StartGirder(EntityUid hull, Vector2 where)
        {
            entMan.SpawnAttachedTo("SheetSteel10", new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
            _ = server.System<ConstructionSystem>().TryStartStructureConstruction(player, "Girder", new EntityCoordinates(hull, where), Angle.Zero);
        }
    }

    /// <summary>The dry run's total is every hull it listed, whatever became of them, and only one that woke counts as come back to.</summary>
    [Test]
    public async Task TheDryRunCountsWhatItWouldHaveDeleted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var sweep = server.System<WGHullSweepSystem>();
        var map = await pair.CreateTestMap();
        EntityUid quiet = default, visited = default, removed = default;

        await server.WaitPost(() =>
        {
            TurnOnStasis(pair);
            quiet = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            visited = BuildHull(pair, map.MapId, new Vector2(600f, 0f), out _);
            removed = BuildHull(pair, map.MapId, new Vector2(900f, 0f), out _);
        });

        try
        {
            await FallAsleep(pair);
            await server.WaitRunTicks(pair.SecondsToTicks(2f));
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCleanupCVars.HullSweepAfter, 1f / 60f);
                sweep.SweepNow();
            });
            await server.WaitRunTicks(30);

            await server.WaitAssertion(() =>
            {
                Assert.That(sweep.WouldSweep.Keys, Is.EquivalentTo(new[] { quiet, visited, removed }), "Precondition: all three are listed.");
                var (hulls, entities, woken, gone) = sweep.DryRunTotals();
                Assert.That((hulls, woken, gone), Is.EqualTo((3, 0, 0)));
                Assert.That(entities, Is.EqualTo(sweep.WouldSweep.Values.Sum()));

                stasis.Wake(visited);
                entMan.DeleteEntity(removed);
                Assert.That(sweep.DryRunTotals(), Is.EqualTo((3, entities, 1, 1)));
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's ship docking marks both hulls; an NPC ship's marks neither, whoever it docks with.</summary>
    [TestCase(true, false, true)]
    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, true, false)]
    public async Task OnlyAPlayersDockingMarksHulls(bool owned, bool npc, bool marks)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var wreck = BuildHull(pair, map.MapId, new Vector2(305f, 0f), out _);
            var ship = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            if (owned)
                entMan.AddComponent<ShuttleDeedComponent>(ship);

            // The raider is the one that isn't owned.
            if (npc)
                entMan.AddComponent<WGEncounterGridComponent>(wreck);

            DockHulls(entMan, ship, wreck);
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(ship), Is.EqualTo(marks));
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(wreck), Is.EqualTo(marks));
            entMan.DeleteEntity(ship);
            entMan.DeleteEntity(wreck);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Docking to a hull from a helm marks both, even in a ship that is nobody's.</summary>
    [Test]
    public async Task DockingFromAHelmMarksBothHulls()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = default, wreck = default, shipPort = default, wreckPort = default, helm = default;

        await server.WaitPost(() =>
        {
            // A tenth of a metre apart, the ports facing each other across the gap.
            ship = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            wreck = BuildHull(pair, map.MapId, new Vector2(305.1f, 0f), out _);
            (shipPort, wreckPort) = AddPorts(entMan, ship, wreck);
            helm = entMan.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship, new Vector2(0.5f, 2.5f)));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var port = entMan.GetComponent<DockingComponent>(shipPort);
            Assert.That(server.System<DockingSystem>().CanDock((shipPort, port), (wreckPort, entMan.GetComponent<DockingComponent>(wreckPort))),
                Is.True, "Precondition: the ports line up.");
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(wreck), Is.False);

            entMan.EventBus.RaiseLocalEvent(helm, new DockRequestMessage
            {
                DockEntity = entMan.GetNetEntity(shipPort),
                TargetDockEntity = entMan.GetNetEntity(wreckPort),
                Actor = helm,
            });

            Assert.That(port.DockedWith, Is.EqualTo(wreckPort), "Precondition: the helm docked the ship.");
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(ship), Is.True, "The ship docked from its helm wasn't marked.");
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(wreck), Is.True, "The wreck a helm docked to wasn't marked.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull a tractor beam takes hold of is marked, so it stays where it is parked.</summary>
    [Test]
    public async Task AHullHeldByABeamIsMarked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(map.Grid);
            var (source, target, emitter, console) = TractorBeamTest.CreateLock(entMan, server.System<SharedMapSystem>(), map.MapId);
            var beam = entMan.GetComponent<TractorBeamEmitterComponent>(emitter);
            var beams = server.System<TractorBeamSystem>();

            // The helper sets the lock by hand; the dish takes hold of it again as one a player set to auto-catch does.
            beams.Release(emitter, beam);
            beam.CooldownRemaining = 0;
            beam.AutoCatch = true;
            beam.AutoCatchConsole = console;
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(target), Is.False);

            beams.RunAutoCatch();
            Assert.That(beam.Target, Is.EqualTo(target), "Precondition: the beam took hold.");
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(target), Is.True, "The hull a beam holds wasn't marked.");

            beam.AutoCatch = false;
            beams.Release(emitter, beam);
            entMan.DeleteEntity(source);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's body marks the hull it is near, and nothing further off.</summary>
    [Test]
    public async Task APlayerNearAHullMarksIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid near = default, far = default;

        await server.WaitPost(() =>
        {
            near = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            far = BuildHull(pair, map.MapId, new Vector2(400f, 0f), out _);
        });

        await Planets.PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(300f - WGHullSweepSystem.TouchRange / 2f, 2f));
        await pair.RunTicksSync(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(near), Is.True, "A hull within a player's reach wasn't marked.");
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(far), Is.False, "A hull a hundred metres off was marked.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull staff spawned or loaded by command is marked from the start; one the game makes isn't.</summary>
    [Test]
    public async Task HullsStaffMakeAreMarked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var vessel = server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>("Metis");
        EntityUid games = default, spawned = default;

        await server.WaitAssertion(() =>
        {
            games = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _);
            Assert.That(server.System<AdminVesselSpawnSystem>().TrySpawnVessel(vessel, map.MapId, new Vector2(600f, 0f), null, out var ship), Is.True);
            spawned = ship!.Value;
        });
        await server.WaitRunTicks(1);

        var before = new HashSet<EntityUid>();
        await server.WaitPost(() =>
        {
            before.UnionWith(Grids(entMan));
            server.ResolveDependency<IConsoleHost>().ExecuteCommand(null, $"loadgrid {(int) map.MapId} {vessel.ShuttlePath} 900 0");
        });

        await server.WaitAssertion(() =>
        {
            var loaded = Grids(entMan);
            loaded.ExceptWith(before);
            Assert.That(loaded, Is.Not.Empty, "Precondition: the command loaded no grid.");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGHullTouchedComponent>(games), Is.False, "A hull the game made was marked.");
                Assert.That(IsLasting(entMan, spawned), Is.True, "A vessel staff spawned isn't kept.");
                foreach (var grid in loaded)
                {
                    Assert.That(IsLasting(entMan, grid), Is.True, "A grid loaded by command isn't kept.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An admin ghost that stays on a hull marks it, but not at once; an ordinary ghost never does.</summary>
    [TestCase("AdminObserver", true)]
    [TestCase("MobObserver", false)]
    public async Task OnlyAnAdminGhostThatStaysMarksAHull(string ghost, bool marks)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hull = default;

        await server.WaitPost(() => hull = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out _));
        await Planets.PlanetFixture.AttachViewer(pair, hull, new Vector2(1.5f, 1.5f), ghost);
        await pair.RunTicksSync(pair.SecondsToTicks(3f));
        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(hull), Is.False, "A ghost passing through marked the hull."));

        await pair.RunTicksSync(pair.SecondsToTicks((float) WGHullSweepSystem.AdminStay.TotalSeconds));
        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(hull), Is.EqualTo(marks)));

        await pair.CleanReturnAsync();
    }

    /// <summary>A piece that breaks off a company's or a lent ship is kept for good; one off a wreck gets the mark the wreck had.</summary>
    [Test]
    public async Task PiecesOfSomebodysShipAreMarked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            server.CfgMan.SetCVar(BattleLoadCVars.FragmentMaxTiles, 0);

            Assert.Multiple(() =>
            {
                Assert.That(PieceIsLasting(100f, _ => { }), Is.Null, "A piece of a wreck was marked.");
                Assert.That(PieceIsLasting(200f, hull => entMan.AddComponent<WGCompanyShipComponent>(hull)), Is.True, "A piece of a company's ship isn't kept.");
                Assert.That(PieceIsLasting(300f, hull => entMan.AddComponent<WGCompanyHangarShipComponent>(hull)), Is.True, "A piece of a company's hangar ship isn't kept.");
                Assert.That(PieceIsLasting(400f, hull => entMan.AddComponent<WGContractLoanerComponent>(hull)), Is.True, "A piece of a lent ship isn't kept.");
                Assert.That(PieceIsLasting(500f, hull => entMan.AddComponent<WGHullTouchedComponent>(hull)), Is.False, "A piece of a hull a player had been at isn't marked as visited.");
            });
        });

        await pair.CleanReturnAsync();

        // Cuts the middle column out of a hull and says how the piece that broke off is marked.
        bool? PieceIsLasting(float y, Action<EntityUid> own)
        {
            var hull = BuildHull(pair, map.MapId, new Vector2(300f, y), out _);
            own(hull);
            var cut = new List<(Vector2i, Tile)>();
            for (var row = 0; row < 5; row++)
            {
                cut.Add((new Vector2i(1, row), Tile.Empty));
            }

            maps.SetTiles(hull, entMan.GetComponent<MapGridComponent>(hull), cut);
            var broken = EntityUid.Invalid;
            var query = entMan.EntityQueryEnumerator<WGGridSplitOriginComponent>();
            while (query.MoveNext(out var piece, out var origin))
            {
                if (origin.Source == hull)
                    broken = piece;
            }

            Assert.That(broken.IsValid(), Is.True, "Precondition: the hull did not split.");
            var lasting = IsLasting(entMan, broken);

            // Gone before the company and loan systems look at ships that are only half set up.
            entMan.DeleteEntity(broken);
            entMan.DeleteEntity(hull);
            return lasting;
        }
    }

    /// <summary>An item that comes aboard from off the hull marks it; one that was there, or is spawned there, doesn't.</summary>
    [Test]
    public async Task AnItemFromElsewhereMarksAHull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid wreck = default, own = default, thrown = default;

        await server.WaitPost(() =>
        {
            wreck = BuildHull(pair, map.MapId, new Vector2(300f, 0f), out own);
            thrown = entMan.SpawnAttachedTo("CrowbarRed", new EntityCoordinates(map.MapUid, new Vector2(330f, 2f)));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var xforms = server.System<SharedTransformSystem>();
            xforms.SetCoordinates(own, new EntityCoordinates(wreck, new Vector2(1.5f, 1.5f)));
            entMan.SpawnAttachedTo("CrowbarRed", new EntityCoordinates(wreck, new Vector2(1.5f, 2.5f)));
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(wreck), Is.False, "The hull's own things marked it.");

            xforms.SetCoordinates(thrown, new EntityCoordinates(wreck, new Vector2(2.5f, 1.5f)));
            Assert.That(entMan.HasComponent<WGHullTouchedComponent>(wreck), Is.True, "Something from elsewhere came aboard and left no mark.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Turns stasis on with no wait and the sweep off, its dry run starting with nothing listed; call on the server thread.</summary>
    private static void TurnOnStasis(TestPair pair)
    {
        var cfg = pair.Server.CfgMan;
        cfg.SetCVar(CCVars.NPCEnabled, false);
        cfg.SetCVar(WGStasisCVars.Idle, 0f);
        cfg.SetCVar(WGStasisCVars.PlayerShips, true);
        cfg.SetCVar(WGStasisCVars.PlayerIdle, 0f);
        cfg.SetCVar(WGStasisCVars.Budget, 1000f);
        cfg.SetCVar(WGCleanupCVars.HullSweepAfter, 0f);
        cfg.SetCVar(WGCleanupCVars.HullSweepDryRun, false);
        cfg.SetCVar(WGCleanupCVars.HullSweepDryRun, WGCleanupCVars.HullSweepDryRun.DefaultValue);
        cfg.SetCVar(WGFloorCleanupCVars.HullVisitMinutes, WGFloorCleanupCVars.HullVisitMinutes.DefaultValue);
        cfg.SetCVar(WGStasisCVars.Enabled, true);

        // The test map's own grid is a hull like any other.
        pair.Server.System<WGHullSweepSystem>().MarkTouched(pair.TestMap!.Grid, lasting: true);
    }

    /// <summary>Whether a hull's mark keeps it for good, or null if it has none.</summary>
    private static bool? IsLasting(IEntityManager entMan, EntityUid hull)
    {
        return entMan.TryGetComponent(hull, out WGHullTouchedComponent? mark) ? mark.Lasting : null;
    }

    /// <summary>Has stasis look at every grid a few times, a tick apart: enough to notice, idle and pause.</summary>
    private static async Task FallAsleep(TestPair pair)
    {
        for (var i = 0; i < 3; i++)
        {
            await pair.Server.WaitPost(pair.Server.System<WGGridStasisSystem>().EvaluateNow);
            if (pair.Settings.Connected)
                await pair.RunTicksSync(1);
            else
                await pair.Server.WaitRunTicks(1);
        }
    }

    /// <summary>A port on the east side of a hull and one on the west side of the next, facing each other.</summary>
    private static (EntityUid West, EntityUid East) AddPorts(IEntityManager entMan, EntityUid west, EntityUid east)
    {
        return (CargoDeck.AddPort(entMan, west, new Vector2(4.5f, 0.5f), 90f), CargoDeck.AddPort(entMan, east, new Vector2(0.5f, 0.5f), -90f));
    }

    /// <summary>Docks a hull to the one east of it, as an autopilot or a jump does.</summary>
    private static void DockHulls(IEntityManager entMan, EntityUid west, EntityUid east)
    {
        var (westPort, eastPort) = AddPorts(entMan, west, east);
        CargoDeck.Dock(entMan, westPort, eastPort);
    }

    /// <summary>Every grid there is.</summary>
    private static HashSet<EntityUid> Grids(IEntityManager entMan)
    {
        var grids = new HashSet<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<MapGridComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            grids.Add(uid);
        }

        return grids;
    }

    /// <summary>A square hull with a wall and a loose item on it; call on the server thread.</summary>
    private static EntityUid BuildHull(TestPair pair, MapId mapId, Vector2 position, out EntityUid item)
    {
        var entMan = pair.Server.EntMan;
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(mapId);
        pair.Server.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 5; x++)
        for (var y = 0; y < 5; y++)
            tiles.Add((new Vector2i(x, y), pair.TestMap!.Tile.Tile));

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, new Vector2(4.5f, 4.5f)));
        item = entMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 2.5f)));
        return grid.Owner;
    }
}
