#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Drydock;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Drydock;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>
/// With every berth taken a ship waits in line, and an idle ship is warned and moved clear for it, unless nobody waits or
/// moving it would strand it or harm somebody.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class IdleBerthTest
{
    private const float Idle = 2f;
    private const float Warning = 4f;

    /// <summary>Why an idle ship keeps its berth.</summary>
    public enum Hold
    {
        None,
        NobodyWaits,
        NoThrust,
        NoHelm,
        HurtCrew,
        Working,
        OwnerAshore,
        PrivateYard,
    }

    [TestCase(Hold.None, TestName = "AnIdleShipGivesItsBerthToOneInLine")]
    [TestCase(Hold.NobodyWaits, TestName = "AnIdleShipStaysWhileNobodyWaits")]
    [TestCase(Hold.NoThrust, TestName = "AShipWithoutThrustIsNotMoved")]
    [TestCase(Hold.NoHelm, TestName = "AShipWithoutAHelmIsNotMoved")]
    [TestCase(Hold.HurtCrew, TestName = "AShipWithHurtCrewIsNotMoved")]
    [TestCase(Hold.Working, TestName = "AShipBeingWorkedOnIsNotMoved")]
    [TestCase(Hold.OwnerAshore, TestName = "AShipWhoseOwnerIsAshoreCanBeKept")]
    [TestCase(Hold.PrivateYard, TestName = "AYardWithoutALineMovesNobody")]
    public async Task IdleShip(Hold hold)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        EntityUid station = default, console = default, idle = default, waiting = default, payer = default, op = default;
        await server.WaitAssertion(() =>
        {
            // The pair puts the cvars back itself.
            server.CfgMan.SetCVar(DrydockCVars.IdleSeconds, Idle);
            server.CfgMan.SetCVar(DrydockCVars.IdleWarningSeconds, Warning);
            server.CfgMan.SetCVar(DrydockCVars.IdleAshoreSeconds, hold == Hold.OwnerAshore ? -1f : 1f);

            EntityUid other;
            (station, console, other) = DrydockTest.LoadDrydock(pair, map.MapId);
            em.GetComponent<WGDrydockConsoleComponent>(other).Locked = true;
            op = DrydockTest.FindOperator(pair, station);
            var opComp = em.GetComponent<WGDrydockOperatorComponent>(op);
            Assert.That(opComp.WaitingLine, Is.True, "Anvilhold should keep a line.");
            opComp.WaitingLine = hold != Hold.PrivateYard;

            idle = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, idle, 5);
            if (hold != Hold.NoHelm)
                DrydockTest.SpawnAnchored(pair, idle, "ComputerShuttle", new Vector2i(2, 2));
            if (hold != Hold.NoThrust)
                em.GetComponent<ShuttleComponent>(idle).LinearThrust[0] = 100f;

            waiting = DrydockTest.CreateDamagedShip(pair, map.MapId, DrydockTest.OutsideBayPos);
            payer = DrydockTest.CreatePayer(pair, map.MapId);

            if (hold == Hold.HurtCrew)
            {
                var hurt = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(idle, 1.5f, 1.5f));
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(null).Owner, hurt);
                // Unharmed by the vacuum here, so it stays critical.
                server.System<SharedGodmodeSystem>().EnableGodmode(hurt);
                server.System<MobStateSystem>().ChangeMobState(hurt, MobState.Critical);
            }

            if (hold == Hold.OwnerAshore)
            {
                em.EnsureComponent<ShipOwnershipComponent>(idle).OwnerUserId = pair.Player!.UserId;
                xforms.SetCoordinates(payer, new EntityCoordinates(station, 8.5f, 12.5f));
            }

            if (hold == Hold.Working)
            {
                var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
                comp.PowerAbortTime = 600f;
                comp.UpgradeWorkTime = 600f;
                comp.MaxRefitDuration = 600f;
                var thruster = DrydockTest.SpawnAnchored(pair, idle, "Thruster", new Vector2i(0, 0));
                drydock.StartJob(console, comp, idle, null, new List<WGDrydockWorkItem>
                {
                    new()
                    {
                        Kind = WGDrydockWorkKind.Upgrade,
                        Target = thruster,
                        Upgrade = "WGRefitThrusters",
                        Tier = 1,
                        LocalPos = new Vector2(0.5f, 0.5f),
                    },
                }, 0);
                Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start.");
            }
        });
        await server.WaitRunTicks(2);

        Vector2 from = default;
        TimeSpan asked = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(drydock.GetBerthedShip(console, em.GetComponent<WGDrydockConsoleComponent>(console)), Is.EqualTo(idle));
            from = xforms.GetWorldPosition(idle);
            asked = timing.CurTime;
            if (hold == Hold.NobodyWaits)
                return;

            drydock.Book(op, em.GetComponent<WGDrydockOperatorComponent>(op), waiting, null, payer, null);
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(console), Is.False, "A taken berth can't be booked.");
            Assert.That(em.TryGetComponent(op, out WGDrydockLineComponent? line) && line.Waiting.Any(w => w.Ship == waiting),
                Is.EqualTo(hold != Hold.PrivateYard), "Only a yard that keeps a line should put the ship in it.");
        });

        await DrydockTest.RunUntil(pair, 80, 10, () => em.HasComponent<WGDrydockBookingComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(idle), Is.True, "The idle ship is gone.");
            var at = xforms.GetWorldPosition(idle);
            if (hold != Hold.None)
            {
                Assert.That((at - from).Length(), Is.LessThan(1f), "The ship should have stayed in its berth.");
                Assert.That(em.HasComponent<WGDrydockBookingComponent>(console), Is.False);
                return;
            }

            var grids = new List<Entity<MapGridComponent>>();
            var box = xforms.GetWorldMatrix(idle).TransformBox(em.GetComponent<MapGridComponent>(idle).LocalAABB);
            server.System<SharedMapSystem>().FindGridsIntersecting(map.MapId, box, ref grids);
            Assert.Multiple(() =>
            {
                Assert.That((timing.CurTime - asked).TotalSeconds, Is.GreaterThanOrEqualTo(Warning), "The crew should have been given time.");
                Assert.That(drydock.HasTilesInBerth(console, em.GetComponent<WGDrydockConsoleComponent>(console), idle), Is.False,
                    "The idle ship should be out of the berth.");
                Assert.That((at - from).Length(), Is.LessThan(300f), "The ship should be left close by.");
                Assert.That(grids.Select(grid => grid.Owner), Is.EquivalentTo(new[] { idle }), "The ship was put into something.");
                Assert.That(em.GetComponent<WGDrydockBookingComponent>(console).Ship, Is.EqualTo(waiting), "The ship in line should get the berth.");
                Assert.That(em.GetComponent<WGDrydockLineComponent>(op).Waiting, Is.Empty, "A booked ship should be out of the line.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only the public yard's dockmaster keeps a line; a booking desk aboard somebody's ship doesn't.</summary>
    [Test]
    public async Task OnlyAnvilholdKeepsALine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        Assert.Multiple(() =>
        {
            foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.TryComp<WGDrydockOperatorComponent>(out var op, factory))
                    Assert.That(op.WaitingLine, Is.EqualTo(proto.ID == "WGDrydockDockmaster"), proto.ID);
            }
        });

        await pair.CleanReturnAsync();
    }
}
