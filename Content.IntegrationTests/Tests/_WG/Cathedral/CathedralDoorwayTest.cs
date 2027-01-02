#nullable enable
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Carrying;
using Content.Server.Nyanotrasen.Item.PseudoItem;
using Content.Server.Station.Components;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nyanotrasen.Item.PseudoItem;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The way out through the torn chapel, with what they sit in and whoever they lead or carry, and never with the Keystone.</summary>
[TestFixture]
[TestOf(typeof(WGTornDoorwaySystem))]
public sealed class CathedralDoorwayTest
{
    [Test]
    public async Task OutWithAllThatIsTheirs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = em.System<SharedTransformSystem>();
        var buckle = em.System<SharedBuckleSystem>();
        var carrying = em.System<CarryingSystem>();
        var hands = em.System<SharedHandsSystem>();
        var pulling = em.System<PullingSystem>();
        var here = await pair.CreateTestMap();
        var station = await pair.CreateTestMap();
        EntityUid ground = default, with = default, stone = default, chair = default, pilgrim = default, bag = default;
        await server.WaitPost(() =>
        {
            // Whoever passes out lets go of what and whom they hold.
            foreach (var map in new[] { here.MapUid, station.MapUid })
                em.System<AtmosphereSystem>().SetMapAtmosphere(map, false, GroundCoverTest.Air(Atmospherics.T20C));

            em.EnsureComponent<BecomesStationComponent>(station.Grid);
            em.SpawnAttachedTo("SpawnPointLatejoin", station.GridCoords);
            ground = CathedralTestGround.Create(em, server.ResolveDependency<ITileDefinitionManager>(), here.MapId);
            with = CathedralTestGround.Put(em, ground, "MobHuman", 6, 0);
        });
        var viewer = await PlanetFixture.AttachViewer(pair, ground, new Vector2(5.5f, 0.5f));
        await server.WaitAssertion(() =>
        {
            stone = CathedralTestGround.Put(em, ground, "WGCathedralKeystone", 5, 0);
            Assert.That(hands.TryPickupAnyHand(viewer, stone, checkActionBlocker: false), Is.True, "Test setup: they can't take the stone.");
        });
        await Opens(false);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.False, "The Keystone goes out by the back.");
            em.DeleteEntity(stone);
            Assert.That(pulling.TryStartPull(viewer, with), Is.True, "Test setup: they don't take the other by the hand.");
        });
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "It leads nowhere.");
            Assert.That(Out(with), Is.True, "Whoever they led stays behind.");

            // In a wheelchair, with the Keystone under it.
            Back(viewer, 5);
            chair = CathedralTestGround.Put(em, ground, "VehicleWheelchair", 5, 0);
            Assert.That(buckle.TryBuckle(viewer, viewer, chair), Is.True, "Test setup: they don't sit down.");
            stone = em.SpawnAttachedTo("WGCathedralKeystone", new EntityCoordinates(chair, Vector2.Zero));
        });
        await Opens(false);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.False, "The Keystone goes out under a chair.");
            em.DeleteEntity(stone);
        });
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "Nobody gets out in a wheelchair.");
            Assert.That(Holds(chair, viewer), Is.True, "Their chair stays behind.");

            // On foot, with the other in the chair.
            Assert.That(buckle.TryUnbuckle(viewer, viewer), Is.True, "Test setup: they don't get up.");
            Back(viewer, 5);
            Back(chair, 6);
            Back(with, 6);
            Assert.That(buckle.TryBuckle(with, with, chair), Is.True, "Test setup: the other doesn't sit down.");
        });
        // Whoever has just changed maps loses hold of what they pull.
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(pulling.TryStartPull(viewer, chair), Is.True, "Test setup: nobody takes hold of the chair."));
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "Nobody gets out who pushes a chair.");
            Assert.That(Out(with), Is.True, "Whoever sat in the chair stays behind.");
            Assert.That(Holds(chair, with), Is.True, "The chair they sat in stays behind.");

            // Over the shoulder of somebody who isn't leaving.
            buckle.TryUnbuckle(with, with);
            Back(viewer, 5);
            Back(with, 5);
            Assert.That(carrying.TryShoulder(with, viewer), Is.True, "Test setup: nobody carries them.");
        });
        await Opens(false);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.False, "Somebody is taken out of the arms of whoever carries them.");
            carrying.DropCarried(with, viewer);
        });
        // And the other way about, once their arms are free.
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(carrying.TryShoulder(viewer, with), Is.True, "Test setup: they don't carry the other."));
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "Nobody gets out who carries somebody.");
            Assert.That(Holds(viewer, with), Is.True, "They lose whoever they carry.");
            carrying.DropCarried(viewer, with);
            Back(viewer, 5);
            pilgrim = CathedralTestGround.Put(em, ground, "WGMobPilgrim", 5, 0);
        });
        // One of the Shard's own doesn't fit through, not even like that.
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(carrying.TryShoulder(viewer, pilgrim), Is.True, "Test setup: they don't carry the pilgrim."));
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "Nobody gets out who carries a pilgrim.");
            Assert.That(Out(pilgrim), Is.False, "A pilgrim is carried off by the back.");
            Assert.That(em.HasComponent<CarryingComponent>(viewer), Is.False, "Their arms are full of nobody.");

            // In a bag it is the same as in somebody's arms.
            Back(viewer, 5);
            Back(with, 5);
            bag = CathedralTestGround.Put(em, ground, "ClothingBackpackHolding", 5, 0);
            Assert.That(hands.TryPickupAnyHand(with, bag, checkActionBlocker: false) && Bagged(viewer), Is.True, "Test setup: they aren't in the other's bag.");
        });
        await Opens(false);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.False, "Somebody is taken out of the bag of whoever carries them.");
            em.System<SharedContainerSystem>().TryRemoveFromContainer(viewer, true);
            Assert.That(hands.TryDrop(with, bag, checkActionBlocker: false) && hands.TryPickupAnyHand(viewer, bag, checkActionBlocker: false) && Bagged(with), Is.True,
                "Test setup: the other isn't in their bag.");
        });
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(viewer), Is.True, "Nobody gets out who has somebody in a bag.");
            Assert.That(Holds(bag, with), Is.True, "They lose whoever is in their bag.");
            em.System<SharedContainerSystem>().TryRemoveFromContainer(with, true);
            Back(viewer, 5);
            Assert.That(Bagged(pilgrim), Is.True, "Test setup: the pilgrim isn't in their bag.");
        });
        await Opens();
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(bag), Is.True, "They leave without their bag.");
            Assert.That(Out(pilgrim), Is.False, "A pilgrim is carried off in a bag.");
        });
        await pair.CleanReturnAsync();
        return;

        bool Out(EntityUid one) => em.GetComponent<TransformComponent>(one).MapUid == station.MapUid;
        bool Holds(EntityUid what, EntityUid one) => em.GetComponent<TransformComponent>(one).ParentUid == what;
        bool Bagged(EntityUid one) => em.System<PseudoItemSystem>().TryInsert(bag, one, em.GetComponent<PseudoItemComponent>(one));
        void Back(EntityUid one, int x) => transform.SetCoordinates(one, new EntityCoordinates(ground, new Vector2(x + 0.5f, 0.5f)));

        // Has the doorway stand where they are, until they are gone or have been in it for long enough.
        async Task Opens(bool leaves = true)
        {
            EntityUid doorway = default;
            await server.WaitPost(() => doorway = CathedralTestGround.Put(em, ground, "WGCathedralTornDoorway", 5, 0));
            if (leaves)
                await CathedralTestGround.Done(pair, () => Out(viewer));
            else
                await PlanetFixture.RunWorldSeconds(pair, 5f);

            await server.WaitPost(() => em.DeleteEntity(doorway));
        }
    }
}
