using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Performance;
using Content.Server.Shuttles.Components;
using Content.Server.Storage.Components;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Lattice;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

[TestFixture]
public sealed class CathedralStrangeTest
{
    private static float Mind(IEntityManager em, EntityUid mob) => em.TryGetComponent<WGDriftComponent>(mob, out var drift) ? drift.Mind : 0f;

    /// <summary>
    /// What is down a well is down the other one after the bell. A lid stops it, and holds nobody for longer than a breath. So does the Sultan's
    /// hymn beside one of the two.
    /// </summary>
    [Test]
    public async Task WellsChangeOver()
    {
        await using var pair = await PoolManager.GetServerClient();
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var wells = em.System<WGWellSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, coin = default, icon = default;
        Entity<WGWellComponent> here = default, there = default;
        await server.WaitAssertion(() =>
        {
            em.AddComponent<WGCathedralLayerComponent>(map.MapUid);
            Entity<WGWellComponent> Well(Vector2 at)
            {
                var uid = em.Spawn("WGCathedralWell", new MapCoordinates(at, map.MapId));
                return (uid, em.GetComponent<WGWellComponent>(uid));
            }

            here = Well(new Vector2(20.5f, 40.5f));
            there = Well(new Vector2(-19.5f, -39.5f));
            var lone = Well(new Vector2(60.5f, 0.5f));
            wells.Pair(em.GetComponent<TransformComponent>(here).MapUid!.Value, Vector2.Zero);
            Assert.That(here.Comp.Other, Is.EqualTo(there.Owner));
            Assert.That(there.Comp.Other, Is.EqualTo(here.Owner));
            Assert.That(lone.Comp.Other, Is.Null);

            mob = em.Spawn("MobHuman", new MapCoordinates(20.5f, 39.5f, map.MapId));
            coin = em.Spawn("SheetSteel1", new MapCoordinates(-19.5f, -40.5f, map.MapId));
            Assert.That(em.System<SharedContainerSystem>().Insert(coin, there.Comp.Down), Is.True);
            Assert.That(wells.ClimbIn(here, mob), Is.True);
            icon = CathedralTestGround.Icon(em, em.GetComponent<TransformComponent>(there).Coordinates.Offset(new Vector2(2f, 0f)));
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            wells.ChangeOver();
            Assert.That(here.Comp.Down.ContainedEntities, Is.EqualTo(new[] { mob }), "They change places where the song doesn't carry.");
            em.DeleteEntity(icon);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var before = Mind(em, mob);
            wells.ChangeOver();
            Assert.That(there.Comp.Down.ContainedEntities, Is.EqualTo(new[] { mob }), "They are where they were.");
            Assert.That(here.Comp.Down.ContainedEntities, Is.EqualTo(new[] { coin }), "What was there didn't come the other way.");
            Assert.That(Mind(em, mob), Is.GreaterThan(before));

            wells.SetLid(there, true);
            wells.ChangeOver();
            Assert.That(there.Comp.Down.ContainedEntities, Is.EqualTo(new[] { mob }), "A lid doesn't stop it.");
            wells.LetOut();
            Assert.That(there.Comp.Lid, Is.False, "They are shut in for good.");
            wells.ChangeOver();
            Assert.That(here.Comp.Down.ContainedEntities, Is.EqualTo(new[] { mob }));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever comes has a candle that leans toward them, wherever they go; it goes out as they die, and can be taken home.</summary>
    [Test]
    public async Task CandlesLean()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var field = em.System<WGCandleFieldSystem>();
        var transform = em.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var layer = em.GetComponent<WGCathedralLayerComponent>(ground);
        var tree = layer.Centre + new Vector2(0.5f, -70.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, tree + new Vector2(20f, 0f));
        await server.WaitAssertion(() =>
        {
            field.Lay(new EntityCoordinates(ground, tree));
            var place = field.Come(pair.Player!.UserId, viewer)!;
            Assert.That(field.Places, Has.Count.EqualTo(1));
            var candle = place.Candle!.Value;
            byte Way(EntityUid of) => em.GetComponent<WGLivingCandleComponent>(of).Way;
            Assert.That((transform.GetWorldPosition(candle) - tree).Length(), Is.InRange(2.5f, 3.5f), "The first isn't by the tree.");
            Assert.That(Way(candle), Is.EqualTo(0).Or.EqualTo(1).Or.EqualTo(15), "It doesn't lean toward them.");

            transform.SetCoordinates(viewer, new EntityCoordinates(ground, tree + new Vector2(0f, -40f)));
            field.Tend();
            Assert.That(Way(candle), Is.InRange(11, 13), "It doesn't follow them.");

            // Snuffed, it is felt once, and it stays dark for a while.
            var before = Mind(em, viewer);
            var other = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, tree));
            Assert.That(field.Snuff(candle, other), Is.True);
            Assert.That(Mind(em, viewer), Is.GreaterThan(before + 20f));
            Assert.That(Way(candle), Is.EqualTo(WGCandleField.Unlit));
            Assert.That(field.Snuff(candle, other), Is.False, "It can be put out twice.");

            // Taken up it burns, and nobody can put it out again.
            var held = field.Take(candle, viewer)!.Value;
            Assert.That(em.System<SharedHandsSystem>().IsHolding(viewer, held), Is.True);
            Assert.That(Way(held), Is.Not.EqualTo(WGCandleField.Unlit));
            Assert.That(field.Snuff(held, other), Is.False);
            em.EnsureComponent<WGChoirMemberComponent>(viewer);
            field.Tend();
            Assert.That(em.GetComponent<WGLivingCandleComponent>(held).Violet, Is.True);
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
            field.Tend();
            Assert.That(Way(held), Is.EqualTo(WGCandleField.Unlit), "It burns for the dead.");
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Alive);
            field.Tend();
            Assert.That(Way(held), Is.Not.EqualTo(WGCandleField.Unlit));
        });
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever runs on the Long Road is on it still, however far they have run. It lets by whoever stood still on a stroke.</summary>
    [Test]
    public async Task RunningNeverEnds([Values] bool stood)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = em.System<SharedTransformSystem>();
        var physics = em.System<SharedPhysicsSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var layer = em.GetComponent<WGCathedralLayerComponent>(ground);
        var third = new Vector2(8f, 6f);
        var way = Vector2.Normalize(third);
        // They come on it well clear of a stroke, or on one.
        var timing = server.ResolveDependency<IGameTiming>();
        var wait = 0d;
        await server.WaitPost(() => wait = ((stood ? WGCathedralBreath.Stroke : 5) - WGCathedralBreath.At(timing.CurTime) + WGCathedralBreath.Length) % WGCathedralBreath.Length);
        await PlanetFixture.RunWorldSeconds(pair, (float) wait);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, layer.Centre + way * (WGCathedralPlanner.LongRoadFrom + 1f));
        await server.WaitPost(() =>
        {
            var plan = em.GetComponent<WGCathedralLandComponent>(ground).Plan!;
            plan.LongRoad = (0, new Vector2i(8, 6));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);

        float Along() => WGLongRoad.Where(transform.GetWorldPosition(viewer) - layer.Centre, third, WGCathedralPlanner.LongRoadFrom).Along;

        // Nothing on the way may stop them, and they never let up: whoever stands still for a moment is let by.
        await server.WaitPost(() =>
        {
            foreach (var fixture in em.GetComponent<FixturesComponent>(viewer).Fixtures.Values)
                physics.SetHard(viewer, fixture, false);
        });

        async Task Run(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                await server.WaitPost(() =>
                {
                    CathedralTestGround.Hold(em, viewer, way);
                    transform.SetWorldPosition(viewer, transform.GetWorldPosition(viewer) + way * 0.12f);
                    physics.SetLinearVelocity(viewer, way * 4f);
                });
                await pair.RunTicksSync(1);
            }
        }

        await Run(300);
        await server.WaitAssertion(() =>
        {
            if (stood)
            {
                Assert.That(Along(), Is.Not.InRange(0f, 30f), "It keeps somebody who stood still.");
                return;
            }

            Assert.That(Along(), Is.InRange(0f, 30f), "They ran out of it.");
            Assert.That(em.GetComponent<WGOnLongRoadComponent>(viewer).Turns, Is.GreaterThan(3));

            // The Sultan's hymn takes them down it like any other road.
            var icon = em.SpawnAttachedTo("WGSultanIcon", em.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(viewer, icon, checkActionBlocker: false), Is.True);
            em.System<WGSultanIconSystem>().SetLit((icon, em.GetComponent<WGSultanIconComponent>(icon)), true);
        });
        if (!stood)
        {
            await Run(330);
            await server.WaitAssertion(() => Assert.That(Along(), Is.Not.InRange(0f, 30f), "It keeps somebody who has the Sultan's hymn with them."));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The Mirror Dock lays out a crew's hull, stripped and open to the path, with their names in its log. Carriers don't fit.</summary>
    [Test]
    public async Task TheirOwnShipLies([Values("Bucket", "Mudskipper", "StratoRat")] string hull)
    {
        await using var pair = await PoolManager.GetServerClient();
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var dock = em.System<WGMirrorDockSystem>();
        var map = await pair.CreateTestMap();
        var wreck = await Wrecked(pair, hull);
        await server.WaitAssertion(() =>
        {
            EntityUid ground = map.MapUid;
            dock.SetBerth(new EntityCoordinates(ground, new Vector2(200f, 200f)), new Vector2(0f, -30f));
            var ship = dock.Lay(new WGMirroredShip(hull, "ISV [Late] Supper", new List<string> { "Ada Moss", "R. [Tamm]" }, false, false), wreck)!.Value;
            var comp = em.GetComponent<WGMirrorShipComponent>(ship);
            var grid = em.GetComponent<MapGridComponent>(ship);
            var middle = em.System<SharedTransformSystem>().GetWorldMatrix(ship).TransformBox(grid.LocalAABB).Center;
            Assert.That((middle - new Vector2(200f, 200f)).Length(), Is.LessThan(1.5f), "She lies beside her berth.");

            var aboard = PlanetFixture.Children(em, ship).ToList();
            Assert.That(aboard, Has.None.Matches<EntityUid>(em.HasComponent<ShuttleConsoleComponent>));
            Assert.That(aboard, Has.None.Matches<EntityUid>(em.HasComponent<ThrusterComponent>));
            Assert.That(aboard, Has.None.Matches<EntityUid>(em.HasComponent<GunComponent>), "Her guns are there for the taking.");
            Assert.That(aboard.Count(em.HasComponent<OccluderComponent>), Is.GreaterThan(8), "There is no ship left.");
            var paper = aboard.Single(em.HasComponent<PaperComponent>);
            Assert.That(FormattedMessage.RemoveMarkupPermissive(em.GetComponent<PaperComponent>(paper).Content), Does.Contain("R. [Tamm]").And.Contain("ISV [Late] Supper"));
            Assert.That(aboard.Any(one => em.TryGetComponent<EntityStorageComponent>(one, out var locker) && locker.Contents.ContainedEntities.Count >= 2), Is.True, "Nothing in the locker.");
            if (comp.Door is { } door)
            {
                Assert.That(em.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
                Assert.That(em.System<SharedTransformSystem>().GetWorldPosition(door).Y, Is.LessThan(200f), "The door is on the far side.");
            }

            // What somebody left aboard isn't hers, and whoever died there isn't either.
            var deck = em.GetComponent<TransformComponent>(paper).Coordinates;
            var (tool, body) = (em.SpawnAttachedTo("Crowbar", deck), em.SpawnAttachedTo("MobHuman", deck));
            em.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            var locker = aboard.First(one => em.TryGetComponent<EntityStorageComponent>(one, out var full) && full.Contents.ContainedEntities.Count >= 2);
            var hidden = em.SpawnAttachedTo("Crowbar", deck);
            Assert.That(em.System<SharedContainerSystem>().Insert(hidden, em.GetComponent<EntityStorageComponent>(locker).Contents), Is.True);
            dock.Clear();
            foreach (var left in new[] { tool, body, hidden })
            {
                Assert.That(em.GetComponent<TransformComponent>(left).ParentUid, Is.EqualTo(ground), "It goes with the ship.");
                Assert.That((em.System<SharedTransformSystem>().GetWorldPosition(left) - new Vector2(200f, 170f)).Length(), Is.LessThan(1f));
            }

            Assert.That(em.GetComponent<TransformComponent>(paper).GridUid, Is.EqualTo(ship));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The last ship to land with a crew lies there soon after, and the one before her is gone. For one that is too big it is a dinghy.</summary>
    [Test]
    public async Task TheLastToLandLiesThere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var server = pair.Server;
        var em = server.EntMan;
        var dock = em.System<WGMirrorDockSystem>();
        var land = em.GetComponent<WGCathedralLandComponent>(ground);
        var field = (Vector2) CathedralDissenterTest.Field(land.Plan!);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, land.Origin - field);
        await server.WaitPost(() => dock.SetBerth(new EntityCoordinates(ground, land.Origin + field), new Vector2(0f, -30f)));

        var first = await Lands("Mudskipper", 14);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MapGridComponent>(first).LocalAABB.Size, Is.EqualTo(new Vector2(19f, 33f)), "It isn't their own hull.");
            Assert.That(em.GetComponent<MetaDataComponent>(first).EntityName, Does.Contain("ISV Mudskipper"));
        });

        var second = await Lands("StratoRat", 61);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MapGridComponent>(second).LocalAABB.Size, Is.EqualTo(new Vector2(7f, 16f)), "A ship that is too big lies there.");
            Assert.That(em.Deleted(first) || em.GetComponent<TransformComponent>(first).MapUid != ground, Is.True, "Two ships lie in one berth.");
        });
        await pair.CleanReturnAsync();
        return;

        async Task<EntityUid> Lands(string hull, int length)
        {
            var was = dock.Ship;
            var map = em.GetComponent<TransformComponent>(ground).MapID;
            await server.WaitPost(() =>
            {
                var ship = server.System<SharedMapSystem>().CreateGridEntity(map);
                var deck = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                for (var x = 0; x < length; x++)
                    server.System<SharedMapSystem>().SetTile(ship, new Vector2i(x, 0), deck);
                em.EnsureComponent<VesselComponent>(ship).VesselId = hull;
                em.System<MetaDataSystem>().SetEntityName(ship, $"ISV {hull}");
                em.System<SharedTransformSystem>().SetCoordinates(ship, new EntityCoordinates(ground, land.Origin - field + new Vector2(-length / 2f, 0f)));
                em.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(length / 2f, 0.5f)));
            });
            await CathedralTestGround.Done(pair, () => dock.Ship is { } lies && lies != was);
            Assert.That(dock.Ship, Is.Not.Null.And.Not.EqualTo(was), $"Nothing lies there for the {hull}.");
            return dock.Ship!.Value;
        }
    }

    /// <summary>Every hull that can be bought can be laid there without an error. Slow: run it after a change to how they are wrecked.</summary>
    [Test, Explicit]
    public async Task EveryHullLies()
    {
        await using var pair = await PoolManager.GetServerClient();
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var dock = em.System<WGMirrorDockSystem>();
        var map = await pair.CreateTestMap();
        var slowest = (Hull: string.Empty, Ms: 0d);
        await server.WaitPost(() => dock.SetBerth(new EntityCoordinates(map.MapUid, new Vector2(200f, 200f)), new Vector2(0f, -30f)));
        foreach (var vessel in server.ProtoMan.EnumeratePrototypes<Content.Shared._NF.Shipyard.Prototypes.VesselPrototype>().OrderBy(one => one.ID))
        {
            var wreck = await Wrecked(pair, vessel.ID);
            await server.WaitAssertion(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var ship = dock.Lay(new WGMirroredShip(vessel.ID, "ISV Late Supper", new List<string> { "Ada Moss" }, false, false), wreck);
                if (clock.Elapsed.TotalMilliseconds > slowest.Ms)
                    slowest = (vessel.ID, clock.Elapsed.TotalMilliseconds);
                Assert.That(ship, Is.Not.Null, vessel.ID);
                Assert.That(PlanetFixture.Children(em, ship!.Value).Count(em.HasComponent<PaperComponent>), Is.EqualTo(1), vessel.ID);
                em.DeleteEntity(ship);
            });
            await server.WaitRunTicks(2);
        }

        TestContext.Out.WriteLine($"The slowest to put down is {slowest.Hull}: {slowest.Ms:0} ms.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A wreck that isn't wanted any more goes a little each tick, also one that is given up before she is whole.</summary>
    [Test]
    public async Task GivenUp([Values] bool whole)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var dock = em.System<WGMirrorDockSystem>();
        var (loads, deletes) = (em.System<WGGridLoadSystem>(), em.System<WGGridDeleteSystem>());
        await CathedralTestGround.Done(pair, () => loads.Pending == 0 && deletes.Pending == 0);
        var before = em.AllEntities<MapGridComponent>().Count();
        WGWreckInMaking wreck = null;
        if (whole)
            wreck = await Wrecked(pair, "Mudskipper");
        // The pool has them deleted in one go.
        var budget = server.CfgMan.GetCVar(PerformanceCVars.GridDeleteBudgetMs);
        try
        {
            await server.WaitAssertion(() =>
            {
                server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, PerformanceCVars.GridDeleteBudgetMs.DefaultValue);
                wreck ??= dock.Begin("Mudskipper");
                dock.Drop(wreck);
                if (!whole)
                    return;

                Assert.That(em.EntityExists(wreck.Ship), Is.True, "She goes in one tick.");
                Assert.That(deletes.Pending, Is.EqualTo(1));
            });
            await CathedralTestGround.Done(pair, () => wreck.Failed && loads.Pending == 0 && deletes.Pending == 0, 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(wreck.Failed, Is.True, "She is still being made.");
                Assert.That(em.AllEntities<MapGridComponent>().Count(), Is.EqualTo(before), "She lies about somewhere.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(PerformanceCVars.GridDeleteBudgetMs, budget));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>One that is still being made as her world goes is given up, and no dinghy is begun in her place.</summary>
    [Test]
    public async Task NoneIsMadeForAWorldThatIsGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var (dock, loads) = (em.System<WGMirrorDockSystem>(), em.System<WGGridLoadSystem>());
        var map = await pair.CreateTestMap();
        var viewer = await PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(-20f, 0f));
        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.1f);
                em.EnsureComponent<VesselComponent>(map.Grid).VesselId = "Mudskipper";
                em.System<SharedTransformSystem>().SetCoordinates(viewer, map.GridCoords);
                dock.SetBerth(new EntityCoordinates(map.MapUid, new Vector2(200f, 200f)), new Vector2(0f, -30f));
                dock.Remember(map.Grid);
            });
            await CathedralTestGround.Done(pair, () => loads.Pending > 0);
            await server.WaitAssertion(() =>
            {
                Assert.That(loads.Pending, Is.EqualTo(1), "Test setup: none is being made.");
                em.FlushEntities();
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                Assert.That(loads.Pending, Is.Zero, "Another is being made.");
                Assert.That(em.AllEntities<MapGridComponent>().Count(), Is.Zero);
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull that is stripped and can be put down.</summary>
    private static async Task<WGWreckInMaking> Wrecked(TestPair pair, string hull)
    {
        WGWreckInMaking wreck = null!;
        await pair.Server.WaitPost(() => wreck = pair.Server.System<WGMirrorDockSystem>().Begin(hull));
        await CathedralTestGround.Done(pair, () => wreck.Ready || wreck.Failed);
        Assert.That(wreck.Ready, Is.True, $"There is no {hull}.");
        return wreck;
    }

    /// <summary>As it is sung her crew are aboard her. Shut eyes see them, open ones don't, and nobody is there twice.</summary>
    [Test]
    public async Task TheyAreAboardAsItIsSung()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var dock = em.System<WGMirrorDockSystem>();
        var transform = em.System<SharedTransformSystem>();
        var land = em.GetComponent<WGCathedralLandComponent>(ground);
        var field = land.Origin + (Vector2) CathedralDissenterTest.Field(land.Plan!);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, field + new Vector2(0f, -12f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        EntityUid ship = default, twin = default;
        var wreck = await Wrecked(pair, "Mudskipper");
        await server.WaitAssertion(() =>
        {
            CathedralDissenterTest.Mow(em, ground, field.Floored());
            dock.SetBerth(new EntityCoordinates(ground, field), new Vector2(0f, -30f));
            var name = em.GetComponent<MetaDataComponent>(viewer).EntityName;
            ship = dock.Lay(new WGMirroredShip("Mudskipper", "ISV Late Supper", new List<string> { name, "R. Tamm" }, false, false), wreck)!.Value;
            Assert.That(dock.Aboard, Has.Count.EqualTo(1));
            twin = dock.Aboard[0];
            Assert.That(em.GetComponent<TransformComponent>(twin).ParentUid, Is.EqualTo(ship));
            // They look on from beside her.
            var hull = transform.GetWorldMatrix(ship).TransformBox(em.GetComponent<MapGridComponent>(ship).LocalAABB);
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, new Vector2(hull.Center.X, hull.Bottom - 2f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() => Assert.That(dock.Aboard, Has.Count.EqualTo(1), "They are gone before anybody has come in."));
        var seen = pair.ToClientUid(twin);
        await client.WaitAssertion(() => Assert.That(client.EntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(seen).Visible, Is.False, "They are there with open eyes."));
        await server.WaitPost(() => em.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer }));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await client.WaitAssertion(() =>
        {
            var sprite = client.EntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(seen);
            Assert.That(sprite.Visible, Is.True, "Nobody is there with their eyes shut.");
            Assert.That(sprite.AllLayers.Count(), Is.GreaterThan(3), "They look like nobody.");
        });

        await server.WaitPost(() => transform.SetCoordinates(viewer, em.GetComponent<TransformComponent>(twin).Coordinates));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dock.Aboard, Is.Empty, "They have met themselves.");
            Assert.That(em.EntityExists(twin), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
