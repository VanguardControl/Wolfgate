#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.Server._NF.Bank;
using Content.Server._WG.Drydock;
using Content.Server._WG.NpcCrew;
using Content.Server.Preferences.Managers;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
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
    /// <summary>World position of a 5x5 hull in the middle of the North berth.</summary>
    private static readonly Vector2 NorthBerth = new(498f, 70f);

    /// <summary>World position of a 5x5 hull in the South berth.</summary>
    private static readonly Vector2 SouthBerth = new(500.5f, -67f);

    /// <summary>World positions near the yard and out of every berth.</summary>
    private static readonly Vector2 Nearby = new(300f, -200f), Elsewhere = new(300f, -400f);

    /// <summary>Why an idle ship keeps its berth.</summary>
    public enum Hold
    {
        None,
        NobodyWaits,
        NoThruster,
        NoHelm,
        HurtCrew,
        Floater,
        Tethered,
        Working,
        ShotAt,
        UnderWay,
        Spinning,
        PrivateYard,
    }

    /// <summary>An idle ship stays while there is a reason for it, and the same ship is moved once the reason is gone.</summary>
    [TestCase(Hold.None, TestName = "AnIdleShipGivesItsBerthToOneInLine")]
    [TestCase(Hold.NobodyWaits, TestName = "AnIdleShipStaysWhileNobodyWaits")]
    [TestCase(Hold.NoThruster, TestName = "AShipWithoutAThrusterIsNotMoved")]
    [TestCase(Hold.NoHelm, TestName = "AShipWithoutAHelmIsNotMoved")]
    [TestCase(Hold.HurtCrew, TestName = "AShipWithHurtCrewIsNotMoved")]
    [TestCase(Hold.Floater, TestName = "AShipWithSomebodyFloatingBesideItIsNotMoved")]
    [TestCase(Hold.Tethered, TestName = "ATetheredShipIsNotMoved")]
    [TestCase(Hold.Working, TestName = "AShipBeingWorkedOnIsNotMoved")]
    [TestCase(Hold.ShotAt, TestName = "AShipShotAtLatelyIsNotMoved")]
    [TestCase(Hold.UnderWay, TestName = "AShipUnderWayIsNotMoved")]
    [TestCase(Hold.Spinning, TestName = "ASpinningShipIsNotMoved")]
    [TestCase(Hold.PrivateYard, TestName = "AYardWithoutALineMovesNobody")]
    public async Task IdleShip(Hold hold)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair, helm: hold != Hold.NoHelm, thruster: hold != Hold.NoThruster);
        var physics = server.System<SharedPhysicsSystem>();
        var other = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            switch (hold)
            {
                case Hold.HurtCrew:
                    other = bench.Person(new EntityCoordinates(bench.Idle, 1.5f, 1.5f));
                    server.System<MobStateSystem>().ChangeMobState(other, MobState.Critical);
                    break;
                case Hold.Floater:
                    other = bench.Person(new EntityCoordinates(bench.Map, SouthBerth + new Vector2(-3f, 2f)));
                    break;
                case Hold.Tethered:
                    other = DrydockTest.CreateShip(pair, bench.MapId, SouthBerth + new Vector2(-60f, 0f));
                    DrydockTest.SetFloor(pair, other, 2);
                    server.System<SharedJointSystem>().CreateDistanceJoint(bench.Idle, other);
                    break;
                case Hold.Working:
                    bench.StartEndlessJob();
                    break;
                case Hold.ShotAt:
                    server.CfgMan.SetCVar(DrydockCVars.ShotSeconds, 600f);
                    var hit = new WGCrewHullHitEvent(bench.Idle, bench.Waiting);
                    em.EventBus.RaiseEvent(EventSource.Local, ref hit);
                    break;
                case Hold.PrivateYard:
                    bench.OpComp.WaitingLine = false;
                    break;
            }

            if (hold != Hold.NobodyWaits)
                bench.Order(bench.Waiting, bench.Payer);
            Assert.That(bench.Line.Any(w => w.Ship == bench.Waiting), Is.EqualTo(hold is not (Hold.NobodyWaits or Hold.PrivateYard)),
                "Only an order at a yard that keeps a line should put the ship in it.");
        });

        if (hold != Hold.None)
        {
            for (var i = 0; i < 50; i++)
            {
                if (hold == Hold.UnderWay)
                    await server.WaitPost(() => physics.SetLinearVelocity(bench.Idle, new Vector2(i % 2 == 0 ? 2f : -2f, 0f)));
                if (hold == Hold.Spinning)
                    await server.WaitPost(() => physics.SetAngularVelocity(bench.Idle, i % 2 == 0 ? 2f : -2f));
                await server.WaitRunTicks(10);
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(bench.InBerth, Is.True, "The ship should have stayed in its berth.");
                Assert.That(em.HasComponent<WGDrydockBookingComponent>(bench.Console), Is.False);

                switch (hold)
                {
                    case Hold.NobodyWaits:
                        bench.Order(bench.Waiting, bench.Payer);
                        break;
                    case Hold.NoThruster:
                        DrydockTest.SpawnAnchored(pair, bench.Idle, "Thruster", new Vector2i(0, 0));
                        break;
                    case Hold.NoHelm:
                        DrydockTest.SpawnAnchored(pair, bench.Idle, "ComputerShuttle", new Vector2i(2, 2));
                        break;
                    case Hold.HurtCrew:
                        server.System<MobStateSystem>().ChangeMobState(other, MobState.Alive);
                        break;
                    case Hold.Floater:
                        em.DeleteEntity(other);
                        break;
                    case Hold.Tethered:
                        server.System<SharedJointSystem>().ClearJoints(bench.Idle);
                        break;
                    case Hold.Working:
                        em.RemoveComponent<WGDrydockJobComponent>(bench.Console);
                        break;
                    case Hold.ShotAt:
                        server.CfgMan.SetCVar(DrydockCVars.ShotSeconds, 0f);
                        break;
                    case Hold.UnderWay:
                        physics.SetLinearVelocity(bench.Idle, Vector2.Zero);
                        break;
                    case Hold.Spinning:
                        physics.SetAngularVelocity(bench.Idle, 0f);
                        break;
                    case Hold.PrivateYard:
                        bench.OpComp.WaitingLine = true;
                        bench.Order(bench.Waiting, bench.Payer);
                        break;
                }
            });
        }

        var from = server.ResolveDependency<IGameTiming>().CurTime;
        await bench.RunUntilMoved();

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(bench.Idle), Is.True, "The idle ship is gone.");
            Assert.That(bench.InBerth, Is.False, "The idle ship should be out of the berth.");
            var grids = new List<Entity<MapGridComponent>>();
            var xforms = server.System<SharedTransformSystem>();
            var box = xforms.GetWorldMatrix(bench.Idle).TransformBox(em.GetComponent<MapGridComponent>(bench.Idle).LocalAABB);
            server.System<SharedMapSystem>().FindGridsIntersecting(bench.MapId, box, ref grids);
            Assert.Multiple(() =>
            {
                Assert.That((server.ResolveDependency<IGameTiming>().CurTime - from).TotalSeconds, Is.GreaterThanOrEqualTo(Bench.Warning),
                    "The crew should have been given time.");
                Assert.That((xforms.GetWorldPosition(bench.Idle) - SouthBerth).Length(), Is.LessThan(300f), "The ship should be left close by.");
                Assert.That(grids.Select(grid => grid.Owner), Is.EquivalentTo(new[] { bench.Idle }), "The ship was put into something.");
                Assert.That(em.GetComponent<WGDrydockBookingComponent>(bench.Console).Ship, Is.EqualTo(bench.Waiting),
                    "The ship in line should get the berth.");
                Assert.That(bench.Line, Is.Empty, "A booked ship should be out of the line.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship docked to the yard is undocked first. Docked again, it is undocked again and its doors get their time anew.</summary>
    [Test]
    public async Task ADockedShipIsCastOffFirst()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var docking = server.System<DockingSystem>();
        EntityUid port = default, yardPort = default;

        await server.WaitAssertion(() =>
        {
            // The yard's port over the South berth faces the bay; the ship's own faces it from below.
            yardPort = docking.GetDocks(bench.Station).Select(dock => dock.Owner)
                .OrderBy(dock => (em.GetComponent<TransformComponent>(dock).LocalPosition - new Vector2(0.5f, -1.5f)).Length())
                .First();
            server.System<SharedTransformSystem>().SetWorldPosition(bench.Idle, bench.OnYard(new Vector2(-2f, -7f)));
            port = CargoDeck.AddPort(em, bench.Idle, new Vector2(2.5f, 4.5f), 180f);
            CargoDeck.Dock(em, port, yardPort);
            Assert.That(bench.InBerth, Is.True, "The docked ship should be in the berth.");
            bench.Order(bench.Waiting, bench.Payer);
        });

        bool Docked() => em.GetComponent<DockingComponent>(port).DockedWith != null;
        WGDrydockIdleShipComponent? Idle() => em.TryGetComponent(bench.Idle, out WGDrydockIdleShipComponent? idle) ? idle : null;
        await DrydockTest.RunUntil(pair, 120, 5, () => Idle()?.MoveAt != null);

        TimeSpan first = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(Idle()?.MoveAt, Is.Not.Null, "The ship should be cast off.");
            Assert.That(Docked(), Is.False, "Casting off should undock it.");
            Assert.That(bench.InBerth, Is.True, "It should be moved only once its doors had time to shut.");
            first = Idle()!.MoveAt!.Value;
        });
        await server.WaitRunTicks(60);
        await server.WaitPost(() => CargoDeck.Dock(em, port, yardPort));
        await DrydockTest.RunUntil(pair, 30, 5, () => !Docked());

        await server.WaitAssertion(() =>
        {
            Assert.That(Docked(), Is.False, "A ship docked again should be cast off again.");
            Assert.That(Idle()?.MoveAt, Is.GreaterThan(first), "Its doors should get their time anew.");
        });
        await bench.RunUntilMoved();
        Assert.That(bench.InBerth, Is.False, "The ship should be moved in the end.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A reason that turns up during the countdown holds it up for a limited time only, and the crew isn't warned all over.</summary>
    [Test]
    public async Task ACountdownPausesForALimitedTime()
    {
        const float warning = 10f, pause = 3f;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var mobs = server.System<MobStateSystem>();
        var person = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.IdleWarningSeconds, warning);
            server.CfgMan.SetCVar(DrydockCVars.IdlePauseSeconds, pause);
            person = bench.Person(new EntityCoordinates(bench.Idle, 1.5f, 1.5f));
            bench.Order(bench.Waiting, bench.Payer);
        });

        TimeSpan? LeaveAt() => em.TryGetComponent(bench.Idle, out WGDrydockIdleShipComponent? idle) ? idle.LeaveAt : null;
        await DrydockTest.RunUntil(pair, 60, 5, () => LeaveAt() != null);

        TimeSpan planned = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(LeaveAt(), Is.Not.Null, "The crew should be warned.");
            planned = LeaveAt()!.Value;
            mobs.ChangeMobState(person, MobState.Critical);
        });
        await server.WaitRunTicks(30 * 20);

        await server.WaitAssertion(() =>
        {
            Assert.That(bench.InBerth, Is.True, "A ship with hurt crew shouldn't be moved, however long it takes.");
            Assert.That((LeaveAt()!.Value - planned).TotalSeconds, Is.InRange(pause - 1, pause + 3), "The countdown should stand still for its limit only.");
            mobs.ChangeMobState(person, MobState.Alive);
        });

        // Its time ran out meanwhile, so only the casting off is left.
        await DrydockTest.RunUntil(pair, 27, 10, () => !bench.InBerth);
        Assert.That(bench.InBerth, Is.False, "The ship should be moved as soon as it can be, without a new warning.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A berth whose ship can't be moved doesn't hold up the line: the next idle ship is asked.</summary>
    [Test]
    public async Task AStuckBerthDoesNotBlockTheLine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair, helm: false);
        var drydock = server.System<WGDrydockSystem>();
        var second = EntityUid.Invalid;
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            var north = em.GetComponent<WGDrydockConsoleComponent>(bench.North);
            north.Locked = false;
            second = bench.Ship(NorthBerth);
            Assert.That(drydock.GetBerthedShip(bench.North, north), Is.EqualTo(second), "The second ship should be in the North berth.");
            bench.Order(bench.Waiting, bench.Payer);
        });
        await DrydockTest.RunUntil(pair, 90, 10, () => em.HasComponent<WGDrydockBookingComponent>(bench.North));

        await server.WaitAssertion(() =>
        {
            Assert.That(bench.InBerth, Is.True, "The ship that can't fly should stay.");
            Assert.That(em.TryGetComponent(bench.North, out WGDrydockBookingComponent? booking) && booking.Ship == bench.Waiting, Is.True,
                "The other idle ship should have made way.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship lying in one berth doesn't take the next one too by reaching a tile over its edge, but does by reaching well in.</summary>
    [Test]
    public async Task ATileOverTheEdgeDoesNotTakeABerth()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair, at: Elsewhere);
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var south = em.GetComponent<WGDrydockConsoleComponent>(bench.Console);
            var north = em.GetComponent<WGDrydockConsoleComponent>(bench.North);
            Assert.That(drydock.TryGetBerth(bench.Console, south, out var home), Is.True, "The South berth should have its area.");
            Assert.That(drydock.TryGetBerth(bench.North, north, out var next), Is.True, "The North berth should have its area.");

            var ship = DrydockTest.CreateShip(pair, bench.MapId, Elsewhere);
            var reach = (int) MathF.Ceiling(next.Area.Bottom - home.Area.Center.Y);
            Strip(pair, ship, 2 * reach);

            // The strip runs from below the South berth to one tile inside the North one, and is centred in the South one.
            var x = MathF.Max(home.Area.Left, next.Area.Left) + 2f;
            DrydockTest.PlaceOver(pair, ship, bench.Station, new Vector2(x, next.Area.Bottom + 1f - reach));
            Assert.That(drydock.GetBerthedShip(bench.North, north), Is.EqualTo(ship), "The ship should reach into the North berth.");
            Assert.That(drydock.GetBerthedShip(bench.North, north, overhang: false), Is.Null, "One tile over the edge shouldn't take the berth.");
            Assert.That(drydock.GetBerthedShip(bench.Console, south, overhang: false), Is.EqualTo(ship), "The ship should still take its own berth.");

            DrydockTest.PlaceOver(pair, ship, bench.Station, new Vector2(x, next.Area.Bottom + 5f - reach));
            Assert.That(drydock.GetBerthedShip(bench.North, north, overhang: false), Is.EqualTo(ship), "A ship that reaches well in should take the berth.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An idle ship lying in two berths at once is moved too, whether a ship waits for either or has booked one.</summary>
    [TestCase(false, TestName = "AShipAcrossTwoBerthsMakesWayForTheLine")]
    [TestCase(true, TestName = "AShipAcrossTwoBerthsMakesWayForABooking")]
    public async Task AcrossTwoBerths(bool booked)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair, at: Elsewhere);
        var drydock = server.System<WGDrydockSystem>();
        var ship = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.IdleBookedSeconds, 1f);
            var south = em.GetComponent<WGDrydockConsoleComponent>(bench.Console);
            var north = em.GetComponent<WGDrydockConsoleComponent>(bench.North);
            Assert.That(drydock.TryGetBerth(bench.Console, south, out var home), Is.True);
            Assert.That(drydock.TryGetBerth(bench.North, north, out var next), Is.True);

            // Booked first, while the South berth is free.
            if (booked)
            {
                bench.Order(bench.Waiting, bench.Payer);
                Assert.That(em.HasComponent<WGDrydockBookingComponent>(bench.Console), Is.True, "The free berth should be booked.");
            }

            north.Locked = false;
            ship = DrydockTest.CreateShip(pair, bench.MapId, Elsewhere);
            var reach = (int) MathF.Ceiling(next.Area.Bottom - home.Area.Center.Y);
            Strip(pair, ship, 2 * reach);
            DrydockTest.SpawnAnchored(pair, ship, "ComputerShuttle", new Vector2i(0, 1));
            DrydockTest.SpawnAnchored(pair, ship, "Thruster", new Vector2i(0, 0));

            // Held where it is put, since it lies through the yard's own hull.
            server.System<SharedPhysicsSystem>().SetBodyType(ship, BodyType.Static);
            var x = MathF.Max(home.Area.Left, next.Area.Left) + 2f;
            DrydockTest.PlaceOver(pair, ship, bench.Station, new Vector2(x, next.Area.Bottom + 5f - reach));
            Assert.That(drydock.GetBerthedShip(bench.Console, south, overhang: false), Is.EqualTo(ship), "The ship should be in the South berth.");
            Assert.That(drydock.GetBerthedShip(bench.North, north, overhang: false), Is.EqualTo(ship), "The ship should be in the North berth.");

            if (!booked)
                bench.Order(bench.Waiting, bench.Payer);
        });

        bool InBerth() => drydock.HasTilesInBerth(bench.Console, em.GetComponent<WGDrydockConsoleComponent>(bench.Console), ship);
        await DrydockTest.RunUntil(pair, 90, 10, () => !InBerth());
        await server.WaitRunTicks(45);
        await server.WaitAssertion(() =>
        {
            Assert.That(InBerth(), Is.False, "The ship should be moved out.");
            Assert.That(new[] { bench.Console, bench.North }.Any(console =>
                em.TryGetComponent(console, out WGDrydockBookingComponent? booking) && booking.Ship == bench.Waiting), Is.True,
                "The other ship should have a berth.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship with a berth booked at another yard gives it up for a place in line at a full one, and keeps it when it can't
    /// have the place.
    /// </summary>
    [Test]
    public async Task ABookingElsewhereIsGivenUpForAPlaceInLine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var second = await bench.SecondPayer();

        await server.WaitAssertion(() =>
        {
            // Stands in for another yard's berth.
            var elsewhere = em.Spawn();
            var booking = em.AddComponent<WGDrydockBookingComponent>(elsewhere);
            booking.Ship = bench.Waiting;
            booking.Payer = bench.Payer;
            booking.Expires = TimeSpan.MaxValue;

            var other = DrydockTest.CreateDamagedShip(pair, bench.MapId, Elsewhere);
            bench.Order(other, bench.Payer);
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(bench.Line.Select(w => w.Ship), Is.EqualTo(new[] { other }), "A player should have one place.");
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(elsewhere), Is.True, "A refused order shouldn't cost the booking.");
            Assert.That(booking.Operator, Is.Not.EqualTo(bench.Op), "The booking should stay with its own yard.");

            bench.Order(bench.Waiting, second.Body);
            Assert.That(bench.Line.Select(w => w.Ship), Is.EqualTo(new[] { other, bench.Waiting }), "The ship should get in line here.");
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(elsewhere), Is.False, "The other yard's berth should be free again.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lays a floor one tile wide and <paramref name="length"/> tiles long.</summary>
    private static void Strip(TestPair pair, EntityUid grid, int length)
    {
        var server = pair.Server;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        var tiles = Enumerable.Range(0, length).Select(y => (new Vector2i(0, y), plating)).ToList();
        server.System<SharedMapSystem>().SetTiles(grid, server.EntMan.GetComponent<MapGridComponent>(grid), tiles);
    }

    /// <summary>
    /// A ship that parks in a berth booked for another one is moved after a short while. The booking doesn't lapse meanwhile,
    /// and ordering again keeps it instead of adding a place in line.
    /// </summary>
    [Test]
    public async Task ABookedBerthIsCleared()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair, at: Nearby);
        TimeSpan expires = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.IdleSeconds, 600f);
            server.CfgMan.SetCVar(DrydockCVars.IdleBookedSeconds, 1f);
            bench.OpComp.BookingTime = 3f;
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(bench.Console), Is.True, "A free berth should be booked.");
            expires = em.GetComponent<WGDrydockBookingComponent>(bench.Console).Expires;
        });
        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(em.GetComponent<WGDrydockBookingComponent>(bench.Console).Expires, Is.EqualTo(expires),
                "Booking again shouldn't hold a berth for longer.");

            server.System<SharedTransformSystem>().SetWorldPosition(bench.Idle, SouthBerth);
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(em.GetComponent<WGDrydockBookingComponent>(bench.Console).Ship, Is.EqualTo(bench.Waiting), "The booking should stay.");
            Assert.That(bench.Line, Is.Empty, "A ship with a booking shouldn't get a place in line as well.");
        });

        // Well past the booking's own three seconds.
        await server.WaitRunTicks(30 * 5);
        await server.WaitAssertion(() =>
        {
            Assert.That(bench.InBerth, Is.True);
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(bench.Console), Is.True, "The booking lapsed while another ship sat in its berth.");
        });
        await bench.RunUntilMoved();

        await server.WaitAssertion(() =>
        {
            Assert.That(bench.InBerth, Is.False, "The ship in the booked berth should be moved.");
            Assert.That(em.TryGetComponent(bench.Console, out WGDrydockBookingComponent? booking) && booking.Ship == bench.Waiting, Is.True,
                "The booking should still be there when the berth is clear.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Booking the berth a ship already sits in, over and over, keeps it there only for a while.</summary>
    [Test]
    public async Task BookingAgainAndAgainDoesNotHoldABerth()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var second = await bench.SecondPayer();
        var drydock = server.System<WGDrydockSystem>();
        var squatter = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.BookingShieldSeconds, 2f);
            em.DeleteEntity(bench.Idle);

            // Damaged, so there is work to book, and with its centre just outside the berth, so the work never starts.
            Assert.That(drydock.TryGetBerth(bench.Console, em.GetComponent<WGDrydockConsoleComponent>(bench.Console), out var berth));
            squatter = DrydockTest.CreateDamagedShip(pair, bench.MapId, bench.OnYard(new Vector2(-2f, berth.Area.Bottom - 3.5f)));
            DrydockTest.SpawnAnchored(pair, squatter, "ComputerShuttle", new Vector2i(2, 2));
            Assert.That(drydock.GetBerthedShip(bench.Console, em.GetComponent<WGDrydockConsoleComponent>(bench.Console)), Is.EqualTo(squatter));
            bench.Order(squatter, second.Body);
            Assert.That(em.GetComponent<WGDrydockBookingComponent>(bench.Console).Ship, Is.EqualTo(squatter), "Its own berth should be booked.");
            bench.Order(bench.Waiting, bench.Payer);
        });

        bool InBerth() => drydock.HasTilesInBerth(bench.Console, em.GetComponent<WGDrydockConsoleComponent>(bench.Console), squatter);
        for (var i = 0; i < 90 && InBerth(); i++)
        {
            await server.WaitPost(() => bench.Order(squatter, second.Body));
            await server.WaitRunTicks(10);
        }

        Assert.That(InBerth(), Is.False, "Booking again and again held the berth.");
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() => Assert.That(
            em.TryGetComponent(bench.Console, out WGDrydockBookingComponent? booking) && booking.Ship == bench.Waiting, Is.True,
            "The berth should go to the ship in line, not stay booked for the one that was moved."));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The line is first come, first served, whoever books while a berth happens to be free. Ordering again keeps a place's
    /// end time, a player has one place, only for a ship nearby, and one who lets a booking lapse has to wait.
    /// </summary>
    [Test]
    public async Task TheLineIsFair()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var second = await bench.SecondPayer();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid later = default, third = default;
        TimeSpan until = default;

        await server.WaitAssertion(() =>
        {
            // Nobody is moved here; the berth is freed by hand.
            server.CfgMan.SetCVar(DrydockCVars.IdleSeconds, 0f);
            later = DrydockTest.CreateDamagedShip(pair, bench.MapId, Elsewhere);
            third = DrydockTest.CreateDamagedShip(pair, bench.MapId, new Vector2(500f, -9000f));

            bench.Order(third, second.Body);
            Assert.That(bench.Line, Is.Empty, "A ship far off shouldn't get a place.");

            bench.Order(bench.Waiting, bench.Payer);
            bench.Order(later, second.Body);
            Assert.That(bench.Line.Select(w => w.Ship), Is.EqualTo(new[] { bench.Waiting, later }));
            until = bench.Line[0].Until;

            xforms.SetWorldPosition(third, Nearby);
            bench.Order(third, second.Body);
            Assert.That(bench.Line.Select(w => w.Ship), Is.EqualTo(new[] { bench.Waiting, later }), "A player should have one place.");

            var first = bench.Line[0].PayerUser;
            bench.Order(bench.Waiting, second.Body);
            Assert.That(bench.Line[0].PayerUser, Is.EqualTo(first), "Nor should they get a second one by ordering for a ship in line.");
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(bench.Line[0].Ship, Is.EqualTo(bench.Waiting), "Ordering again should keep the place.");
            Assert.That(bench.Line[0].Until, Is.EqualTo(until), "Ordering again shouldn't buy more time.");

            // The second in line is quicker to ask for the berth that just came free.
            bench.OpComp.BookingTime = 3f;
            xforms.SetWorldPosition(bench.Idle, new Vector2(900f, 900f));
            bench.Order(later, second.Body);
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(bench.Console), Is.False, "The one who waited longer should come first.");
        });
        await DrydockTest.RunUntil(pair, 30, 5, () => em.HasComponent<WGDrydockBookingComponent>(bench.Console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGDrydockBookingComponent>(bench.Console).Ship, Is.EqualTo(bench.Waiting));
            Assert.That(bench.Line.Select(w => w.Ship), Is.EqualTo(new[] { later }));
        });

        // The first never comes, so the berth goes to the second.
        await DrydockTest.RunUntil(pair, 60, 5, () =>
            em.TryGetComponent(bench.Console, out WGDrydockBookingComponent? booking) && booking.Ship == later);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.TryGetComponent(bench.Console, out WGDrydockBookingComponent? booking) && booking.Ship == later, Is.True,
                "The next in line should get a berth that went unused.");
            bench.Order(bench.Waiting, bench.Payer);
            Assert.That(bench.Line, Is.Empty, "Whoever let a berth go to waste should have to wait before getting in line again.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player who drops out for a moment keeps their place, and loses it when they stay away.</summary>
    [TestCase(2, true, TestName = "AShortAbsenceKeepsAPlaceInLine")]
    [TestCase(8, false, TestName = "ALongAbsenceLosesAPlaceInLine")]
    public async Task Absence(int seconds, bool kept)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bench = await Bench.Create(pair);
        var second = await bench.SecondPayer();
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.IdleSeconds, 0f);
            server.CfgMan.SetCVar(DrydockCVars.LineAwaySeconds, 5f);
            bench.Order(bench.Waiting, second.Body);
            Assert.That(bench.Line, Has.Count.EqualTo(1));
            server.PlayerMan.SetAttachedEntity(second.Session, null);
        });
        await server.WaitRunTicks(30 * seconds);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(second.Session, second.Body));
        await server.WaitRunTicks(60);

        Assert.That(bench.Line, Has.Count.EqualTo(kept ? 1 : 0));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// With its owner on the yard a ship gets more time, though its owner is out of the game and a stranger is aboard. Then it
    /// is moved like any other.
    /// </summary>
    [Test]
    public async Task AnOwnerAshoreGetsMoreTime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var bench = await Bench.Create(pair);
        var owner = await bench.SecondPayer();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(DrydockCVars.IdleAshoreSeconds, 14f);
            em.EnsureComponent<ShipOwnershipComponent>(bench.Idle).OwnerUserId = owner.Session.UserId;
            server.System<SharedTransformSystem>().SetCoordinates(owner.Body, new EntityCoordinates(bench.Station, 8.5f, 12.5f));
            server.System<SharedGodmodeSystem>().EnableGodmode(owner.Body);
            server.PlayerMan.SetAttachedEntity(owner.Session, null);
            bench.Person(new EntityCoordinates(bench.Idle, 1.5f, 1.5f));
            bench.Order(bench.Waiting, bench.Payer);
        });

        await server.WaitRunTicks(30 * 8);
        await server.WaitAssertion(() =>
        {
            Assert.That(bench.InBerth, Is.True);
            Assert.That(em.GetComponent<WGDrydockIdleShipComponent>(bench.Idle).LeaveAt, Is.Null, "The owner ashore should have more time.");
        });
        await bench.RunUntilMoved();
        Assert.That(bench.InBerth, Is.False, "The extra time should end.");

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

    /// <summary>
    /// Anvilhold with only its South berth open, a flyable ship idle in it, and a damaged ship outside whose player can pay.
    /// The times are cut to seconds; the pair puts the cvars back itself.
    /// </summary>
    private sealed class Bench
    {
        public const float Warning = 4f;

        private TestPair _pair = default!;
        public MapId MapId;
        public EntityUid Map, Station, Console, North, Op, Idle, Waiting, Payer;

        private IEntityManager Em => _pair.Server.EntMan;

        public WGDrydockOperatorComponent OpComp => Em.GetComponent<WGDrydockOperatorComponent>(Op);

        public List<WGDrydockWaiter> Line => Em.TryGetComponent(Op, out WGDrydockLineComponent? line) ? line.Waiting : new List<WGDrydockWaiter>();

        public bool InBerth => _pair.Server.System<WGDrydockSystem>()
            .HasTilesInBerth(Console, Em.GetComponent<WGDrydockConsoleComponent>(Console), Idle);

        public static async Task<Bench> Create(TestPair pair, bool helm = true, bool thruster = true, Vector2? at = null)
        {
            var server = pair.Server;
            var map = await pair.CreateTestMap();
            var bench = new Bench { _pair = pair, MapId = map.MapId, Map = map.MapUid };
            await server.WaitAssertion(() =>
            {
                server.CfgMan.SetCVar(DrydockCVars.IdleSeconds, 2f);
                server.CfgMan.SetCVar(DrydockCVars.IdleAshoreSeconds, 0f);
                server.CfgMan.SetCVar(DrydockCVars.IdleWarningSeconds, Warning);
                server.CfgMan.SetCVar(DrydockCVars.IdlePauseSeconds, 2f);

                (bench.Station, bench.Console, bench.North) = DrydockTest.LoadDrydock(pair, map.MapId);
                server.EntMan.GetComponent<WGDrydockConsoleComponent>(bench.North).Locked = true;
                bench.Op = DrydockTest.FindOperator(pair, bench.Station);
                bench.Idle = bench.Ship(at ?? SouthBerth, helm, thruster);
                bench.Waiting = DrydockTest.CreateDamagedShip(pair, map.MapId, DrydockTest.OutsideBayPos);
                bench.Payer = DrydockTest.CreatePayer(pair, map.MapId);
            });
            await server.WaitRunTicks(2);
            return bench;
        }

        /// <summary>A 5x5 ship. Its thruster and helm have no power, which doesn't keep it from being moved.</summary>
        public EntityUid Ship(Vector2 at, bool helm = true, bool thruster = true)
        {
            var ship = DrydockTest.CreateShip(_pair, MapId, at);
            DrydockTest.SetFloor(_pair, ship, 5);
            if (helm)
                DrydockTest.SpawnAnchored(_pair, ship, "ComputerShuttle", new Vector2i(2, 2));
            if (thruster)
                DrydockTest.SpawnAnchored(_pair, ship, "Thruster", new Vector2i(0, 0));
            return ship;
        }

        /// <summary>The world position of a point on the yard, whose map file puts its grid off the origin.</summary>
        public Vector2 OnYard(Vector2 local)
        {
            return _pair.Server.System<SharedTransformSystem>().ToWorldPosition(new EntityCoordinates(Station, local));
        }

        /// <summary>Somebody with a mind and no player, unharmed by the vacuum, who stays in the state a test puts them in.</summary>
        public EntityUid Person(EntityCoordinates at)
        {
            var server = _pair.Server;
            var person = Em.SpawnAttachedTo("MobHuman", at);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null).Owner, person);
            server.System<SharedGodmodeSystem>().EnableGodmode(person);
            // Wolfmed would wake somebody unhurt the next time it looks at them.
            Em.RemoveComponent<WolfmedConsciousnessComponent>(person);
            return person;
        }

        /// <summary>A second player in a body of their own, with money.</summary>
        public async Task<(ICommonSession Session, EntityUid Body)> SecondPayer()
        {
            var server = _pair.Server;
            var session = await server.AddDummySession();
            await PoolManager.WaitUntil(server, () => server.ResolveDependency<IServerPreferencesManager>().HavePreferencesLoaded(session));
            var body = EntityUid.Invalid;
            await server.WaitAssertion(() =>
            {
                body = Em.Spawn("MobHuman", new MapCoordinates(0, 0, MapId));
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(session.UserId).Owner, body);
                Em.EnsureComponent<BankAccountComponent>(body);
                Assert.That(server.System<BankSystem>().TryBankDeposit(body, 1_000_000, tax: false), Is.True, "Could not fund the second payer.");
            });
            return (session, body);
        }

        /// <summary>Orders a repair for a ship from the dockmaster.</summary>
        public void Order(EntityUid ship, EntityUid payer)
        {
            _pair.Server.System<WGDrydockSystem>().Book(Op, OpComp, ship, null, payer, null);
        }

        /// <summary>Starts work on the idle ship that won't end by itself.</summary>
        public void StartEndlessJob()
        {
            var comp = Em.GetComponent<WGDrydockConsoleComponent>(Console);
            comp.PowerAbortTime = comp.UpgradeWorkTime = comp.MaxRefitDuration = 600f;
            var thruster = DrydockTest.SpawnAnchored(_pair, Idle, "Thruster", new Vector2i(4, 0));
            _pair.Server.System<WGDrydockSystem>().StartJob(Console, comp, Idle, null, new List<WGDrydockWorkItem>
            {
                new()
                {
                    Kind = WGDrydockWorkKind.Upgrade,
                    Target = thruster,
                    Upgrade = "WGRefitThrusters",
                    Tier = 1,
                    LocalPos = new Vector2(4.5f, 0.5f),
                },
            }, 0);
            Assert.That(Em.HasComponent<WGDrydockJobComponent>(Console), Is.True, "The job should start.");
        }

        /// <summary>Runs up to half a minute, until the ship is out of its berth and the booking pass has seen it.</summary>
        public async Task RunUntilMoved()
        {
            await DrydockTest.RunUntil(_pair, 90, 10, () => !InBerth);
            await _pair.Server.WaitRunTicks(45);
        }
    }
}
