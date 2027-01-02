#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Mind;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What becomes of the Shard's dead: they don't pile up, and nobody sees them go.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralRemainsSystem))]
public sealed class CathedralRemainsTest
{
    /// <summary>
    /// A squad that has fallen lies there for as long as a visitor is by, and is gone with its gear and what was spilt once nobody has it on their screen.
    /// What a visitor has picked up or put into somebody's bag stays, and so does what wasn't the squad's, and the body of a player.
    /// </summary>
    [Test]
    public async Task TheDeadGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var rules = server.ProtoMan.Index<WGCathedralPrototype>("WGCathedral");
        var (lie, most) = (rules.DeadLie, rules.MostDead);
        var hands = em.System<SharedHandsSystem>();
        var (viewer, men, _) = await watch.MeetSquad();
        var gear = new List<EntityUid>();
        var (taken, strange, player, puddle) = (EntityUid.Invalid, EntityUid.Invalid, EntityUid.Invalid, EntityUid.Invalid);
        var (bag, stashed) = (EntityUid.Invalid, EntityUid.Invalid);
        var fell = TimeSpan.Zero;
        try
        {
            // Well before a stroke: on one they may go behind somebody's back.
            Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 4 and < 20, 80), Is.True);
            await server.WaitAssertion(() =>
            {
                rules.DeadLie = TimeSpan.FromSeconds(12);
                foreach (var man in men)
                    gear.AddRange(em.System<InventorySystem>().GetHandOrInventoryEntities(man));
                taken = hands.EnumerateHeld(men[1]).First();
                strange = em.SpawnAtPosition("Crowbar", em.GetComponent<TransformComponent>(men[0]).Coordinates);
                Assert.That(em.System<InventorySystem>().TryEquip(men[0], strange, "pocket1", silent: true, force: true), Is.True, "He has no pocket.");
                // A pilgrim with a bag, who falls among them.
                men.Add(em.SpawnAtPosition("WGMobPilgrim", em.GetComponent<TransformComponent>(men[0]).Coordinates));
                bag = em.SpawnAtPosition("WGPilgrimSatchel", em.GetComponent<TransformComponent>(men[0]).Coordinates);
                Assert.That(em.System<InventorySystem>().TryEquip(men[^1], bag, "back", silent: true, force: true), Is.True, "They can't carry a bag.");
                gear.Add(bag);

                var mobs = em.System<MobStateSystem>();
                foreach (var man in men)
                    mobs.ChangeMobState(man, MobState.Dead);
                fell = watch.Now;
                // One who came back among them, and would be one of them but for that.
                player = em.SpawnAtPosition("WGMobPilgrim", em.GetComponent<TransformComponent>(men[0]).Coordinates);
                var minds = em.System<MindSystem>();
                minds.TransferTo(minds.CreateMind(null, "Somebody"), player);
                mobs.ChangeMobState(player, MobState.Dead);
                // Where nobody lies or walks: whoever does takes some of it along.
                var clear = Enumerable.Range(0, 8).Select(turn => watch.At(men[0]) + new Angle(turn * Math.PI / 4).ToVec() * 3f)
                    .MaxBy(spot => men.Append(viewer).Min(one => (watch.At(one) - spot).Length()));
                Assert.That(em.System<PuddleSystem>().TrySpillAt(new EntityCoordinates(watch.Ground, watch.Centre + clear), new Solution("Blood", 20), out puddle, sound: false), Is.True);

                Assert.That(men.Concat(gear), Has.All.Matches<EntityUid>(one => em.HasComponent<WGCathedralRemainsComponent>(one)), "Nobody has noted them.");
                Assert.That(new[] { player, strange }, Has.None.Matches<EntityUid>(one => em.HasComponent<WGCathedralRemainsComponent>(one)), "Those aren't theirs.");
                em.System<SharedTransformSystem>().DropNextTo(taken, viewer);
            });
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() =>
            {
                Assert.That(hands.TryPickupAnyHand(viewer, taken, checkActionBlocker: false), Is.True, "He can't take it up.");
                stashed = em.SpawnAtPosition("Crowbar", em.GetComponent<TransformComponent>(men[0]).Coordinates);
                Assert.That(em.System<SharedStorageSystem>().Insert(bag, stashed, out _, playSound: false), Is.True, "It doesn't fit into the bag.");
            });
            await PlanetFixture.RunWorldSeconds(pair, 1f);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.HasComponent<WGCathedralRemainsComponent>(taken), Is.False, "It is still theirs.");
                Assert.That(hands.TryDrop(viewer, taken, checkActionBlocker: false), Is.True);
            });
            gear.Remove(taken);

            Assert.That(await watch.Until(() => watch.Now - fell > rules.DeadLie + TimeSpan.FromSeconds(5), 20), Is.True);
            await server.WaitAssertion(() =>
            {
                Assert.That(WGCathedralBreath.At(watch.Now), Is.LessThan(WGCathedralBreath.Stroke), "It was later than this test thinks.");
                Assert.That(men.Append(puddle), Has.All.Matches<EntityUid>(em.EntityExists), "They went before the visitor's eyes.");
                watch.Put(viewer, watch.At(men[0]) + new Vector2(0f, 60f));
            });
            Assert.That(await watch.Until(() => !men.Concat(gear).Append(puddle).Any(em.EntityExists), 30), Is.True,
                $"They are left to lie: {string.Join(", ", men.Concat(gear).Append(puddle).Where(em.EntityExists).Select(one => em.ToPrettyString(one)))}.");
            await server.WaitAssertion(() =>
            {
                Assert.That(new[] { taken, strange, stashed, player }, Has.All.Matches<EntityUid>(em.EntityExists), "Something went that wasn't theirs.");
                Assert.That(new[] { strange, stashed }, Has.All.Matches<EntityUid>(one => em.GetComponent<TransformComponent>(one).ParentUid == watch.Ground),
                    "It isn't where they lay.");

                // No more than so many, however short a while they have been dead.
                (rules.DeadLie, rules.MostDead) = (TimeSpan.FromHours(1), 4);
                men.Clear();
                for (var i = 0; i < 7; i++)
                {
                    var one = em.SpawnAtPosition("WGMobPilgrim", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(strange) + new Vector2(i, 0f)));
                    em.System<MobStateSystem>().ChangeMobState(one, MobState.Dead);
                    men.Add(one);
                }
            });
            Assert.That(await watch.Until(() => men.Count(em.EntityExists) <= 4, 20), Is.True, "They pile up.");
            await PlanetFixture.RunWorldSeconds(pair, 5f);
            await server.WaitAssertion(() => Assert.That(men.Count(em.EntityExists), Is.EqualTo(4), "More are taken away than have to be."));
        }
        finally
        {
            (rules.DeadLie, rules.MostDead) = (lie, most);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Who got up from one of the Shard's dead stays while a visitor is near, and is gone a while after that. Who got up from a player isn't forgotten so soon.</summary>
    [Test]
    public async Task WhoGotUpGoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var rules = server.ProtoMan.Index<WGCathedralPrototype>("WGCathedral");
        var (roam, remains) = (rules.RisenRoam, em.System<WGCathedralRemainsSystem>());
        var at = new Vector2(0f, -70f);
        try
        {
            EntityUid pilgrim = default, player = default;
            var before = new HashSet<EntityUid>();
            var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + at + new Vector2(25f, 0f));
            await server.WaitAssertion(() =>
            {
                rules.RisenRoam = TimeSpan.FromSeconds(4);
                before.UnionWith(Remade());
                em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
                pilgrim = em.SpawnAtPosition("WGMobPilgrim", new EntityCoordinates(watch.Ground, watch.Centre + at));
                player = em.SpawnAtPosition("MobHuman", new EntityCoordinates(watch.Ground, watch.Centre + at + new Vector2(3f, 0f)));
                em.EnsureComponent<WGCathedralVisitorComponent>(player);
            });
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() =>
            {
                foreach (var body in new[] { pilgrim, player })
                {
                    em.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
                    Assert.That(em.System<WGRemadeConversionSystem>().TryStartConversion(body, instant: true), Is.True);
                }
            });

            IEnumerable<EntityUid> Remade() => em.AllEntities<WGRemadeComponent>().Select(one => one.Owner);
            EntityUid[] Risen() => Remade().Where(one => !before.Contains(one)).ToArray();
            Assert.That(await watch.Until(() => Risen().Length == 2, 20), Is.True, "They don't get up.");
            EntityUid theirs = default, other = default;
            await server.WaitAssertion(() =>
            {
                theirs = Risen().Single(one => em.HasComponent<WGCathedralRemainsComponent>(one));
                other = Risen().Single(one => one != theirs);
            });
            await PlanetFixture.RunWorldSeconds(pair, 8f);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(theirs), Is.True, "It goes with a visitor near.");
                Assert.That(remains.Up, Is.EqualTo(1));
                watch.Put(viewer, at + new Vector2(0f, 110f));
            });
            Assert.That(await watch.Until(() => !em.EntityExists(theirs), 20), Is.True, "It walks about for ever.");
            await PlanetFixture.RunWorldSeconds(pair, 3f);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(other), Is.True, "That one was a player.");
                Assert.That(remains.Up, Is.Zero);
                em.DeleteEntity(other);
            });
        }
        finally
        {
            rules.RisenRoam = roam;
        }

        await pair.CleanReturnAsync();
    }
}
