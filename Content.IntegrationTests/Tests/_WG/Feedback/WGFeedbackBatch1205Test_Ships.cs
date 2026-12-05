#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Vehicles;
using Content.Server._CE.ZLevels.Core;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.DockLock;
using Content.Server._WG.Drydock;
using Content.Server._WG.JudgeLine;
using Content.Server._WG.Traders;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.StationEvents.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Ship, vehicle and cleanup reports from the 2026-12-05 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205ShipsTest
{
    /// <summary>#1717: folding chairs, body bags and folding tables fall through a planet's air layers like items.</summary>
    [Test]
    public async Task FoldablesFallLikeItemsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "ChairFolding", "BodyBag", "TableFolding" })
                {
                    var components = server.ProtoMan.Index<EntityPrototype>(id).Components;
                    Assert.That(components.ContainsKey("CEZPhysics"), Is.True, $"{id} has no z-level physics.");
                    Assert.That(components.ContainsKey("GravityAffected"), Is.True, $"{id} ignores gravity.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1627: a luggage tug bought on its own comes boxed instead of standing on the trader's desk.</summary>
    [Test]
    public async Task LoneTugComesBoxedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var grid = map.Grid.Owner;
            foreach (var x in new[] { -1, 1, 2 })
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            maps.SetTile(grid, map.Grid.Comp, new Vector2i(0, -1), map.Tile.Tile);

            var trader = em.SpawnEntity("WGTraderWolfgate", new EntityCoordinates(grid, 0.5f, 0.5f));
            var customer = em.SpawnEntity("MobHuman", new EntityCoordinates(grid, 1.5f, 0.5f));
            em.SpawnEntity("Table", new EntityCoordinates(grid, 0.5f, -0.5f));

            var traderComp = em.GetComponent<TraderComponent>(trader);
            var shop = em.GetComponent<TraderShopComponent>(trader);
            server.System<TraderSystem>().RefreshTable((trader, traderComp));

            var shopSys = server.System<TraderShopSystem>();
            var price = shopSys.GetStock((trader, shop)).First(e => e.Item == "WGLuggageTug").Price;
            if (price > 0)
            {
                var cash = em.SpawnEntity("SpaceCash", new EntityCoordinates(grid, 0.5f, -0.5f));
                server.System<SharedStackSystem>().SetCount(cash, price);
            }

            Assert.That(shopSys.TryCheckout((trader, shop), (trader, traderComp), customer,
                new Dictionary<string, int> { ["WGLuggageTug"] = 1 }), Is.True, "The tug didn't sell.");

            var containers = server.System<SharedContainerSystem>();
            var boxed = false;
            var parcels = em.EntityQueryEnumerator<TraderParcelComponent>();
            while (parcels.MoveNext(out var uid, out var parcel))
            {
                if (containers.TryGetContainer(uid, parcel.ContainerId, out var container)
                    && container.ContainedEntities.Any(e => em.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "WGLuggageTug"))
                    boxed = true;
            }

            Assert.That(boxed, Is.True, "a lone tug was left bare on the trader's desk.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1699 and round 434's biomass crates: space cleanup counts only an entity whose centre sits well inside a wall as
    /// wall-stuck; one in a closed doorway or resting against a wall is kept.
    /// </summary>
    [Test]
    public async Task OnlyDeepWallContactsAreStuckTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var physics = server.System<SharedPhysicsSystem>();
            var cleanup = server.System<SpaceCleanupSystem>();
            var grid = map.Grid.Owner;
            foreach (var x in new[] { 2, 3, 4 })
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var wall = em.SpawnEntity("WallSolid", new EntityCoordinates(grid, 2.5f, 0.5f));
            var door = em.SpawnEntity("Airlock", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            // Both triangles fill the half of the tile below its centre's y = x line.
            var diagonalWall = em.SpawnEntity("WallShuttleDiagonal", new EntityCoordinates(grid, 3.5f, 0.5f));
            var diagonalWindow = em.SpawnEntity("WindowDiagonal", new EntityCoordinates(grid, 4.5f, 0.5f));

            (Robust.Shared.Physics.Dynamics.Fixture Fix, Robust.Shared.Physics.Transform Xf, Vector2 At) Body(EntityUid uid) =>
                (em.GetComponent<FixturesComponent>(uid).Fixtures.Values.First(f => f.Hard),
                    physics.GetLocalPhysicsTransform(uid),
                    em.GetComponent<TransformComponent>(uid).LocalPosition);

            bool Stuck(EntityUid uid, Vector2 offset)
            {
                var (fix, xf, at) = Body(uid);
                return cleanup.WGStuckIn(uid, fix, xf, at + offset);
            }

            // 0.12 m in from the diagonal face, and further than 0.15 m from the straight ones.
            var shallowDiagonal = new Vector2(0.2f, 0.2f) + new Vector2(0.12f, -0.12f) * 0.70710678f;

            Assert.Multiple(() =>
            {
                Assert.That(Stuck(wall, Vector2.Zero), Is.True,
                    "an entity in the middle of a wall isn't stuck, so the test proves nothing.");
                Assert.That(Stuck(wall, new Vector2(0.47f, 0f)), Is.False,
                    "a crate resting against a wall counts as stuck in it.");
                Assert.That(Stuck(door, Vector2.Zero), Is.False,
                    "an item a closed door shut over counts as stuck in a wall.");
                Assert.That(Stuck(diagonalWall, new Vector2(0.3f, -0.3f)), Is.True,
                    "an entity deep in a diagonal wall isn't stuck.");
                Assert.That(Stuck(diagonalWindow, new Vector2(0.3f, -0.3f)), Is.True,
                    "an entity deep in a diagonal window isn't stuck.");
                Assert.That(Stuck(diagonalWall, shallowDiagonal), Is.False,
                    "an entity 0.12 m inside a diagonal wall's face counts as stuck.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1706: a cybernetic limb floating in space isn't swept up as junk.</summary>
    [Test]
    public async Task CyberLimbInSpaceIsKeptTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var arm = server.EntMan.SpawnEntity("JawsOfLifeLeftArm", new MapCoordinates(new Vector2(2000f, 2000f), map.MapId));
            Assert.That(server.System<SpaceCleanupSystem>().WGShouldEntityCleanup(arm, 1f), Is.False,
                "space cleanup deletes a detached cybernetic arm.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1793: the Judge Line holds off a hull moving too fast to dock with, and docks again once it slows well down.</summary>
    [Test]
    public async Task JudgeLineHoldsOffAFastHullTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var physics = server.System<SharedPhysicsSystem>();
            var line = server.System<WGJudgeLineSystem>();
            physics.SetBodyType(grid, BodyType.Dynamic);

            void Speed(float speed)
            {
                physics.SetLinearVelocity(grid, new Vector2(speed, 0f));
                Assert.That(server.EntMan.GetComponent<PhysicsComponent>(grid).LinearVelocity.Length(), Is.EqualTo(speed).Within(0.01f),
                    "the hull's speed didn't take, so the test proves nothing.");
            }

            Speed(WGJudgeLineSystem.HoldOffSpeed + 5f);
            Assert.That(line.TooFastToDock(grid, false), Is.True, "the judges try to dock with a cruising hull.");

            Speed((WGJudgeLineSystem.HoldOffSpeed + WGJudgeLineSystem.ResumeDockSpeed) / 2f);
            Assert.That(line.TooFastToDock(grid, false), Is.False, "a slow hull is held off before docking.");
            Assert.That(line.TooFastToDock(grid, true), Is.True, "the judges go in to dock before the hull has slowed right down.");

            Speed(WGJudgeLineSystem.ResumeDockSpeed);
            Assert.That(line.TooFastToDock(grid, true), Is.True, "the judges go in to dock at exactly the resume speed.");

            Speed(0f);
            Assert.That(line.TooFastToDock(grid, true), Is.False, "the judges stay off a stopped hull.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1816: a hull just short of lift sinks at a guaranteed rate instead of hanging in the gap.</summary>
    [Test]
    public void PartialLiftAlwaysSinksTest()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CEZLevelsSystem.WgSinkFactor(0.96f), Is.EqualTo(CEZLevelsSystem.WGMinPartialSink).Within(1e-4f),
                "a hull at 96% lift hangs at 4% of gravity.");
            Assert.That(CEZLevelsSystem.WgSinkFactor(0.6f), Is.EqualTo(0.4f).Within(1e-4f), "a weak hull sinks slower than 1 - lift.");
            Assert.That(CEZLevelsSystem.WgSinkFactor(0.4f), Is.EqualTo(1f), "under half lift no longer falls freely.");
            Assert.That(CEZLevelsSystem.WgSinkFactor(float.NaN), Is.EqualTo(1f), "an unknown lift doesn't fall freely.");
        });
    }

    /// <summary>#1730: a vehicle that can't smash, as the luggage tug is set, stops at what other vehicles break.</summary>
    [Test]
    public async Task NonSmashingVehicleStopsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await VehicleRigs.Build(pair, maxX: 60);
        var server = pair.Server;
        var em = server.EntMan;
        var target = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGLuggageTug")
                .TryGetComponent<GridVehicleMoverComponent>(out var tug, em.ComponentFactory) && !tug.CanSmash, Is.True,
                "the luggage tug still smashes what it hits.");

            VehicleRigs.Mover(rig).CanSmash = false;
            target = em.SpawnEntity("Girder", new EntityCoordinates(rig.Grid, 12.5f, 2.5f));
            em.AddComponent<VehicleSmashableComponent>(target);
        });
        await server.WaitRunTicks(2);

        await VehicleRigs.Seat(rig);
        await server.WaitPost(() => VehicleRigs.Hold(rig, MoveButtons.Right));
        await server.WaitRunTicks(240);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(target), Is.False, "a vehicle that can't smash broke what it hit.");
            Assert.That(VehicleRigs.LocalPosition(rig).X, Is.LessThan(12.5f), "a vehicle that can't smash drove through.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1751: a deedless bluespace event grid and the pieces split off it can't be broken at a drydock.</summary>
    [Test]
    public async Task EventGridsAreNotBrokenTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var drydock = server.System<WGDrydockSystem>();

            // As BluespaceErrorRule leaves an event grid, and as LinkedLifecycleGridSystem links a piece split off it.
            var vgroid = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridParentComponent>(vgroid);
            em.AddComponent<WGBluespaceEventGridComponent>(vgroid);
            var piece = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridChildComponent>(piece).LinkedUid = vgroid;

            var bought = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridParentComponent>(bought);
            em.AddComponent<ShuttleDeedComponent>(bought);
            var boughtPiece = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridChildComponent>(boughtPiece).LinkedUid = bought;

            // A bought ship whose deed was taken away, and a piece still linked to it: stale links, not an event.
            var stripped = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridParentComponent>(stripped);
            var strippedPiece = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<LinkedLifecycleGridChildComponent>(strippedPiece).LinkedUid = stripped;

            // An event grid with no lifecycle parent left splits, and its piece splits again: LinkedLifecycleGridSystem
            // links neither, so only the event's own mark carries over.
            var unlinked = maps.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<WGBluespaceEventGridComponent>(unlinked);
            var splitPiece = maps.CreateGridEntity(map.MapId).Owner;
            var split = new Robust.Server.Physics.GridSplitEvent(new[] { unlinked, splitPiece }, unlinked);
            em.EventBus.RaiseLocalEvent(unlinked, ref split);
            var splitAgain = maps.CreateGridEntity(map.MapId).Owner;
            var resplit = new Robust.Server.Physics.GridSplitEvent(new[] { splitPiece, splitAgain }, splitPiece);
            em.EventBus.RaiseLocalEvent(splitPiece, ref resplit);

            var console = em.SpawnEntity("WGComputerChopShop", new MapCoordinates(0, 0, map.MapId));
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);

            Assert.Multiple(() =>
            {
                Assert.That(drydock.BreakRefusal(console, comp, vgroid), Is.Not.Null, "an event grid can be broken.");
                Assert.That(drydock.BreakRefusal(console, comp, piece), Is.Not.Null, "a piece split off an event grid can be broken.");
                Assert.That(drydock.IsEventGrid(bought), Is.False, "a bought ship counts as an event grid.");
                Assert.That(drydock.IsEventGrid(boughtPiece), Is.False, "a piece of a bought ship counts as an event grid.");
                Assert.That(drydock.IsEventGrid(map.Grid.Owner), Is.False, "a plain grid counts as an event grid.");
                Assert.That(drydock.IsEventGrid(stripped), Is.False, "a deedless bought ship counts as an event grid.");
                Assert.That(drydock.IsEventGrid(strippedPiece), Is.False, "a stale piece of a bought ship counts as an event grid.");
                Assert.That(drydock.IsEventGrid(splitPiece), Is.True, "a piece split off an unlinked event grid can be broken.");
                Assert.That(drydock.IsEventGrid(splitAgain), Is.True, "a piece split off that piece can be broken.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1806: a Judge's port lock clamps the other ship too; an ordinary lock still lets it cast off.</summary>
    [Test]
    public async Task JudgeClampHoldsTheOtherShipTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        (EntityUid Grid, EntityUid Dock, EntityUid Helm) ours = default, theirs = default;

        await pair.Server.WaitAssertion(() =>
        {
            // Two decks 0.1 m apart, their ports facing each other across the gap, as in WGDockLockTest.
            ours = Deck(new Vector2(500f, 500f), 0, 2, new Vector2(-1f, 0f));
            theirs = Deck(new Vector2(500f - 3.1f, 500f), 2, 0, new Vector2(1f, 0f));
        });

        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            var docking = em.System<DockingSystem>();
            var locks = em.System<WGDockLockSystem>();
            var ourDock = Port(ours.Dock);
            var theirDock = Port(theirs.Dock);
            Assert.That(docking.CanDock(ourDock, theirDock), Is.True, "Precondition: the ports line up.");
            docking.Dock(ourDock, theirDock);

            locks.SetLocked(ours.Dock, true);
            Assert.That(locks.RefusesUndock(theirs.Helm, theirDock, null), Is.False, "an ordinary lock clamps the other ship.");

            locks.SetLocked(ours.Dock, true, clamp: true);
            Assert.Multiple(() =>
            {
                Assert.That(locks.RefusesUndock(theirs.Helm, theirDock, null), Is.True, "the other ship casts off from a Judge's clamp.");
                Assert.That(locks.RefusesUndock(theirs.Helm, ourDock, null), Is.True, "nor by the clamped port itself.");
                Assert.That(locks.RefusesUndock(ours.Helm, ourDock, null), Is.True, "the Judge's own helm undocks a clamped port.");

                var theirAll = new List<NetEntity> { em.GetNetEntity(theirs.Dock) };
                locks.HoldLocked(theirs.Helm, theirAll, null);
                Assert.That(theirAll, Is.Empty, "Undock All on the other ship breaks a Judge's clamp.");
            });

            locks.SetLocked(ours.Dock, false);
            docking.Undock(ourDock);
        });

        await pair.CleanReturnAsync();

        (EntityUid Grid, EntityUid Dock, EntityUid Helm) Deck(Vector2 at, int dockTile, int helmTile, Vector2 facing)
        {
            var maps = em.System<SharedMapSystem>();
            var xforms = em.System<SharedTransformSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 3; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            xforms.SetWorldPosition(grid.Owner, at);
            var dock = em.SpawnEntity("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(dockTile + 0.5f, 0.5f)));
            xforms.SetLocalRotation(dock, facing.ToWorldAngle());
            var helm = em.SpawnEntity("ComputerShuttle", new EntityCoordinates(grid.Owner, new Vector2(helmTile + 0.5f, 0.5f)));
            return (grid.Owner, dock, helm);
        }

        Entity<DockingComponent> Port(EntityUid uid) => (uid, em.GetComponent<DockingComponent>(uid));
    }
}
