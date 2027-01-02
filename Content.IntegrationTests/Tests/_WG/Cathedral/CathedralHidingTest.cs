#nullable enable
using System;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Strange;
using Content.Server.Nyanotrasen.Item.PseudoItem;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nyanotrasen.Item.PseudoItem;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Somebody in a bag or down a well: who sees them there, who has them out again, and a body that was put out of sight.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralHidingTest
{
    [Test]
    public async Task InABagAndDownAWell()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var containers = em.System<SharedContainerSystem>();
        var wells = em.System<WGWellSystem>();
        var spot = Vector2.Zero;
        await server.WaitPost(() => spot = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + spot);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        // All of it is over before the next bell.
        await CathedralStrokeTest.Until(watch, 5);
        EntityUid beadle = default, dead = default, bag = default, statue = default, well = default;
        WGWellComponent shaft = default!;
        await server.WaitAssertion(() =>
        {
            em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            bag = Spawn("ClothingBackpackHolding", 0f);
            well = Spawn("WGCathedralWell", -2f);
            shaft = em.GetComponent<WGWellComponent>(well);
            Assert.That(IntoTheBag(), Is.True, "Test setup: they don't fit into the bag.");

            // One of the beadles is dead and down the well, and another stands by.
            beadle = CathedralStrokeTest.Stand(watch, spot + new Vector2(0f, 3f), beadle: true);
            dead = CathedralStrokeTest.Stand(watch, spot + new Vector2(0f, -1f));
            em.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            Assert.That(containers.Insert(dead, shaft.Down), Is.True, "Test setup: the body doesn't go down the well.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsFound(dead), Is.False, "They come upon somebody who is down a well.");
            Assert.That(watch.News.IsHidden(viewer), Is.True, "They can be seen in a bag.");
            Assert.That(watch.News.Suspicion(beadle, viewer), Is.Zero, "Somebody makes something of a bag.");
            statue = Spawn("WGCathedralStrokeWatcherLeft", 1.2f);
            em.System<WGCathedralStrokeSystem>().Ring();
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGStrokeWatcherComponent>(statue).Struck, Is.False, "A statue strikes somebody in a bag.");
            em.DeleteEntity(statue);
            Assert.That(containers.Remove(dead, shaft.Down), Is.True, "Test setup: the body stays down the well.");
        });
        Assert.That(await watch.Until(() => IsFound(dead), 8), Is.True, "Nobody comes upon them where they can be seen.");
        await server.WaitAssertion(() => Assert.That(watch.News.Suspicion(beadle, viewer), Is.Zero, "Somebody they can't see is taken to have done it."));

        await HauledOut("a bag", IntoTheBag);
        await HauledOut("a well", () =>
        {
            var into = wells.ClimbIn((well, shaft), viewer);
            wells.SetLid((well, shaft), true);
            return into;
        });
        await server.WaitAssertion(() => Assert.That(shaft.Lid, Is.False, "They have them out through the lid."));
        await pair.CleanReturnAsync();
        return;

        EntityUid Spawn(string proto, float up) => em.SpawnAttachedTo(proto, new EntityCoordinates(watch.Ground, watch.Centre + spot + new Vector2(0f, up)));
        bool IntoTheBag() => em.System<PseudoItemSystem>().TryInsert(bag, viewer, em.GetComponent<PseudoItemComponent>(viewer));
        bool IsFound(EntityUid body) => em.GetComponent<WGWatcherComponent>(body).Found;

        // A beadle who wonders about them looks on as they get in, and is after them then.
        async Task HauledOut(string what, Func<bool> getsIn)
        {
            await server.WaitPost(() =>
            {
                containers.TryRemoveFromContainer(viewer, true);
                watch.Put(viewer, spot);
                watch.Put(beadle, spot + new Vector2(0f, 3f));
            });
            await PlanetFixture.RunWorldSeconds(pair, 1f);
            await server.WaitAssertion(() =>
            {
                watch.News.Put(beadle, viewer, WGSuspicion.Stranger + 10f);
                Assert.That(getsIn(), Is.True, $"Test setup: they don't get into {what}.");
            });
            Assert.That(await watch.Until(() => em.GetComponent<WGCathedralVisitorComponent>(viewer).Found, 3), Is.True, $"Whoever saw them get into {what} doesn't know.");
            await server.WaitPost(() =>
            {
                watch.Put(beadle, watch.At(viewer) + new Vector2(0f, 1.2f));
                watch.News.Put(beadle, viewer, WGSuspicion.Most);
            });
            Assert.That(await watch.Until(() => !containers.IsEntityInContainer(viewer), 8), Is.True, $"Nobody has them out of {what}.");
        }
    }
}
