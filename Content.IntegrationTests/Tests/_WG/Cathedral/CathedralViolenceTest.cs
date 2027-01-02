#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.BalanceStats;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.FarCall;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.FarCall;
using Content.Shared.Bed.Sleep;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard's people make of violence and noise that isn't a shot: a grenade, a gun that stands by itself, a shove, something broken, a flash and a horn.</summary>
[TestFixture]
[TestOf(typeof(WGLastBlowSystem))]
public sealed class CathedralViolenceTest
{
    /// <summary>Tiles within which everybody hears a blast, a little short of it for those who walk on meanwhile.</summary>
    private const float Earshot = WGSuspicion.ShotReach - 4f;

    /// <summary>Pilgrims who are up and about within so many tiles of a place.</summary>
    private static List<EntityUid> Near(CathedralNewsTest.Watch watch, Vector2 at, float within)
    {
        var (em, mobs) = (watch.Ent, watch.Ent.System<MobStateSystem>());
        return em.AllEntities<WGTimetableWalkerComponent>().Select(one => one.Owner)
            .Where(one => em.GetComponent<TransformComponent>(one).MapUid == watch.Ground && (watch.At(one) - at).Length() < within && mobs.IsAlive(one)
                          && em.GetComponentOrNull<WGWatcherComponent>(one)?.Beadle == false && !em.HasComponent<SleepingComponent>(one) && !em.HasComponent<WGShakenComponent>(one))
            .ToList();
    }

    private static bool Sees(CathedralNewsTest.Watch watch, EntityUid pilgrim) => watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim).EyesOpen;

    /// <summary>Places so many tiles from somebody with nothing between that stops a look or a shot.</summary>
    private static IEnumerable<Vector2> InSightOf(CathedralNewsTest.Watch watch, EntityUid mob, float off)
    {
        var em = watch.Ent;
        var (at, map) = (watch.At(mob), em.GetComponent<TransformComponent>(mob).MapID);
        return Enumerable.Range(0, 32).Select(i => at + new Angle(i * Math.PI / 16).ToVec() * off)
            .Where(place => em.System<SharedInteractionSystem>().InRangeUnobstructed(new MapCoordinates(watch.Centre + place, map), new MapCoordinates(watch.Centre + at, map), off + 1f,
                CollisionGroup.Opaque | CollisionGroup.BulletImpassable, em.HasComponent<MobStateComponent>));
    }

    /// <summary>Those who are still alive of whoever somebody has hurt.</summary>
    private static List<EntityUid> Hurt(CathedralNewsTest.Watch watch, EntityUid by)
    {
        return watch.Ent.AllEntities<WGLastBlowComponent>().Where(one => one.Comp.By == by && !watch.Ent.System<MobStateSystem>().IsDead(one.Owner)).Select(one => one.Owner).ToList();
    }

    /// <summary>One of those a visitor has hurt dies of it, which is what they lacked to be a known face.</summary>
    private static void Dies(CathedralNewsTest.Watch watch, EntityUid hurt, EntityUid viewer)
    {
        var faces = watch.Ent.System<WGCathedralFacesSystem>();
        faces.Forget();
        faces.Count(viewer, WGFaceTally.Known - WGFaceTally.Fighter);
        Assert.That(faces.Worst(), Is.Empty);
        watch.Ent.System<MobStateSystem>().ChangeMobState(hurt, MobState.Dead);
        Assert.That(faces.Worst(), Is.EqualTo(new[] { watch.Ent.GetComponent<MetaDataComponent>(viewer).EntityName }), "The dead are held against nobody.");
    }

    /// <summary>Puts a visitor beside a road, away from any house, until some come along it together with their eyes shut.</summary>
    private static async Task<(CathedralNewsTest.Watch Watch, EntityUid Viewer, EntityUid Pilgrim)> Meet(TestPair pair)
    {
        var watch = await CathedralNewsTest.Build(pair, 5);
        var plan = watch.Ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!;
        var built = plan.Cells.Where(cell => cell.Value is WGCathedralCell.Built or WGCathedralCell.Walk).Select(cell => (Vector2) cell.Key).ToArray();
        var at = plan.Roads[0].Line.First(point => point.Length() is > 50f and < 100f && built.All(cell => (cell - point).Length() > 10f));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + at);
        await pair.Server.WaitPost(() => watch.Ent.System<SharedGodmodeSystem>().EnableGodmode(viewer));
        EntityUid pilgrim = default;
        Assert.That(await watch.Until(() =>
        {
            pilgrim = Near(watch, watch.At(viewer), 16f).FirstOrDefault(one => !Sees(watch, one) && Near(watch, watch.At(one), 4f).Count(other => !Sees(watch, other)) >= 3);
            return pilgrim.IsValid();
        }, 240), Is.True, "Nobody comes along the road together.");
        return (watch, viewer, pilgrim);
    }

    /// <summary>
    /// A grenade opens every eye in earshot, and the dead are held against whoever threw it. Those near whoever set off a flashbang know who
    /// that was. After that a shove is felt by whoever gets it, and a window or a door broken is heard. Both cost a penitent the marks, and
    /// whoever has washed at the font has a name again.
    /// </summary>
    [Test]
    public async Task AGrenadeAShoveAndAWindow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (watch, viewer, pilgrim) = await Meet(pair);
        var em = watch.Ent;
        var mobs = em.System<MobStateSystem>();
        EntityUid grenade = default;
        await server.WaitPost(() =>
        {
            watch.Put(viewer, watch.At(pilgrim) + new Vector2(0f, 8f));
            grenade = em.SpawnAttachedTo("ExGrenade", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            em.System<ThrowingSystem>().TryThrow(grenade, new Vector2(0f, -7f), 10f, viewer);
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.8f);
        var heard = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            // It goes off once whoever threw it is well away from them.
            watch.Put(viewer, watch.At(viewer) + new Vector2(0f, 20f));
            heard = Near(watch, watch.At(grenade), Earshot).Where(one => !Sees(watch, one)).ToList();
            Assert.That(heard, Has.Count.GreaterThan(5), "Too few of them walk with shut eyes for this to show anything.");
            em.System<TriggerSystem>().Trigger(grenade, viewer);
        });

        // Word of it takes longer than this to get about.
        await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        List<EntityUid> Up() => heard.Where(one => em.EntityExists(one) && mobs.IsAlive(one)).ToList();
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Up().Where(one => !Sees(watch, one)), Is.Empty, "Somebody walks on with shut eyes.");
            Assert.That(Up().Where(one => watch.News.Suspicion(one, viewer) > 0f), Is.Empty, "Somebody knows who it was, with nobody there.");
        }));
        Assert.That(await watch.Until(() => Hurt(watch, viewer).Count > 0, 10), Is.True, "Nobody it has hurt knows whose it was.");
        await server.WaitAssertion(() =>
        {
            var beside = watch.At(Up()[0]) + new Vector2(0f, 3f);
            watch.Put(viewer, beside);
            watch.News.Forgive(viewer);
            var canon = em.System<WGCathedralCanonSystem>();
            var waits = canon.Waiting;
            em.System<TriggerSystem>().Trigger(em.SpawnAttachedTo("GrenadeFlashBang", new EntityCoordinates(watch.Ground, watch.Centre + beside + new Vector2(0f, 10f))), viewer);
            Assert.That(canon.Waiting, Is.EqualTo(waits + 1), "A flashbang isn't heard again across the world.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        await server.WaitAssertion(() =>
        {
            var near = Up().Where(one => (watch.At(one) - watch.At(viewer)).Length() < WGSuspicion.BlowReach / 2f).ToList();
            Assert.That(near, Is.Not.Empty);
            Assert.That(near.Where(one => watch.News.Suspicion(one, viewer) < WGSuspicion.Hunted), Is.Empty, "Somebody beside whoever set it off doesn't know who it was.");
        });
        await server.WaitAssertion(() =>
        {
            Dies(watch, Hurt(watch, viewer)[0], viewer);

            // A mine names whoever stepped on it.
            var mine = em.SpawnAttachedTo("LandMineExplosive", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            Assert.That(em.System<WGFightStatsSystem>().WhoseBlast(mine, viewer), Is.Null, "Whoever steps on a mine is blamed for it.");
            em.DeleteEntity(mine);
        });

        await server.WaitAssertion(() =>
        {
            var shoved = Near(watch, watch.At(viewer), Earshot).MinBy(one => (watch.At(one) - watch.At(viewer)).Length());
            Assert.That(shoved.IsValid(), Is.True, "There is nobody left to shove.");
            watch.Put(viewer, watch.At(shoved) + new Vector2(1.2f, 0f));
            var way = em.EnsureComponent<WGPenitentComponent>(viewer);
            em.System<WGPenitentSystem>().Mark((viewer, way), WGCathedralChapelKind.Belfry);
            Wash();
            var shove = new DisarmedEvent(shoved, viewer, 0f);
            em.EventBus.RaiseLocalEvent(shoved, ref shove);
            Assert.That(watch.News.Suspicion(shoved, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Stranger), "Nobody minds a shove.");
            Assert.That(way.Marks, Is.Empty, "A penitent shoves people, and the chapels don't mind.");
            Assert.That(em.HasComponent<WGNamelessComponent>(viewer), Is.False, "Somebody without a name shoves people, and is nobody still.");

            var beside = new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer) + new Vector2(2f, 0f));
            foreach (var what in new[] { "WGCathedralWindow", "WGCathedralHatch", "WGCathedralDoor", "WGCathedralWallBoard", "WGCathedralBench" })
            {
                Break(what, _ => { });
                Assert.That(watch.News.Suspicion(shoved, viewer), Is.Zero, $"Whoever stands beside {what} when it breaks is blamed for it.");
                Assert.That(em.HasComponent<WGNamelessComponent>(viewer), Is.True);
                Break(what, thing => em.EventBus.RaiseLocalEvent(thing, new AttackedEvent(viewer, viewer, beside)));
                Assert.That(watch.News.Suspicion(shoved, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Broke), $"Nobody hears {what} break, or it is nobody's.");
                Assert.That(em.HasComponent<WGNamelessComponent>(viewer), Is.False);
            }

            Break("WGCathedralLamp", thing => em.EventBus.RaiseLocalEvent(thing, new ThrowHitByEvent(viewer, viewer, thing, new ThrownItemComponent())));
            Assert.That(watch.News.Suspicion(shoved, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Broke), "Nobody hears a lamp break that something is thrown at.");

            // They are forgiven what they have done, and have no name.
            void Wash() => em.System<WGCathedralFontSystem>().Wash(viewer, TimeSpan.FromMinutes(10));

            void Break(string what, Action<EntityUid> hit)
            {
                Wash();
                var thing = em.SpawnAttachedTo(what, beside);
                hit(thing);
                em.System<DamageableSystem>().TryChangeDamage(thing, new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5000), true);
                Assert.That(em.IsQueuedForDeletion(thing) || em.GetComponentOrNull<WGHandLampComponent>(thing)?.Broken == true, Is.True, $"{what} can't be broken.");
                em.DeleteEntity(thing);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A horn is a word said aloud and a whistle a scream, and both are heard again across the world. Whoever is flashed knows by whom, and
    /// sees nobody until it has worn off. A Canine's howl is a scream, and the one for its pack is heard from far beyond that, here and over there.
    /// </summary>
    [Test]
    public async Task AHornAWhistleAndAFlash()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var em = watch.Ent;
        var (viewer, men, _) = await watch.MeetSquad();
        var canon = em.System<WGCathedralCanonSystem>();
        var hands = em.System<SharedHandsSystem>();
        void StepUp() => watch.Put(viewer, InSightOf(watch, men[0], 3f).First());
        Assert.That(await watch.Until(() =>
        {
            StepUp();
            return WGCathedralBreath.At(watch.Now) is > 1 and < 40;
        }, 80), Is.True);
        foreach (var (what, least) in new[] { ("Pen", 0f), ("BikeHorn", WGSuspicion.Word), ("SyndicateWhistle", WGSuspicion.Scream) })
        {
            await server.WaitAssertion(() =>
            {
                StepUp();
                watch.News.Forgive(viewer);
                var waits = canon.Waiting;
                var item = em.SpawnAttachedTo(what, new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
                Assert.That(hands.TryPickup(viewer, item), Is.True);
                Assert.That(em.System<SharedInteractionSystem>().UseInHandInteraction(viewer, item), Is.True);
                Assert.That(watch.News.Suspicion(men[0], viewer), least > 0f ? Is.InRange(least, least + 1f) : Is.Zero, $"That isn't what {what} comes to.");
                Assert.That(canon.Waiting - waits, Is.EqualTo(least > 0f ? 1 : 0), $"{what} is heard again, or isn't.");
                em.DeleteEntity(item);
            });
            // One word in 3 s counts.
            await PlanetFixture.RunWorldSeconds(pair, 3.2f);
        }

        await server.WaitAssertion(() =>
        {
            em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            Assert.That(hands.TryPickup(viewer, em.SpawnAttachedTo("WeaponPistolMk58", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)))), Is.True);
            foreach (var man in men)
            {
                em.System<SharedFlashSystem>().Flash(man, viewer, null, TimeSpan.FromSeconds(8), 0.8f);
                Assert.That(watch.News.Suspicion(man, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Hunted), "Somebody doesn't know who flashed them.");
            }
        });
        // The gun in the hand would have settled it in two.
        await StayBeside(4);
        await server.WaitAssertion(() => Assert.That(men.Select(man => watch.News.Suspicion(man, viewer)), Is.All.LessThan(WGSuspicion.Hunted), "They see who is there, flashed as they are."));
        await StayBeside(8);
        await server.WaitAssertion(() => Assert.That(men.Select(man => watch.News.Suspicion(man, viewer)), Has.Some.EqualTo(WGSuspicion.Most), "It never wears off."));

        var canine = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + watch.At(viewer), "WGMobCanine");
        Assert.That(await watch.Until(() => em.HasComponent<WGCathedralVisitorComponent>(canine) && WGCathedralBreath.At(watch.Now) is > 1 and < 60, 20), Is.True);
        await server.WaitAssertion(() =>
        {
            var (alive, waits) = (men.First(man => em.System<MobStateSystem>().IsAlive(man)), canon.Waiting);
            watch.Put(canine, watch.At(alive) + new Vector2(WGSuspicion.ScreamReach + 6f, 0f));
            watch.News.Forgive(canine);
            em.System<WGFarCallSystem>().Call((canine, em.GetComponent<WGFarCallerComponent>(canine)), server.ProtoMan.Index<WGFarCallPrototype>("WGFarHowl"));
            Assert.Multiple(() =>
            {
                Assert.That(watch.News.Suspicion(alive, canine), Is.InRange(WGSuspicion.Scream, WGSuspicion.Scream + 1f), "It calls its pack and nobody hears it.");
                Assert.That(canon.Waiting - waits, Is.EqualTo(1), "Its call isn't heard again.");
            });
        });
        await PlanetFixture.RunWorldSeconds(pair, 3.2f);
        await server.WaitAssertion(() =>
        {
            var alive = men.First(man => em.System<MobStateSystem>().IsAlive(man));
            watch.Put(canine, watch.At(alive) + new Vector2(3f, 0f));
            watch.News.Forgive(canine);
            em.System<ChatSystem>().TryEmoteWithChat(canine, "Howl", ignoreActionBlocker: true);
            Assert.That(watch.News.Suspicion(alive, canine), Is.InRange(WGSuspicion.Scream, WGSuspicion.Scream + 1f), "It howls beside them and nobody minds.");
        });
        await pair.CleanReturnAsync();

        async Task StayBeside(int seconds)
        {
            for (var second = 0; second < seconds; second++)
            {
                await server.WaitPost(StepUp);
                await PlanetFixture.RunWorldSeconds(pair, 1f);
            }
        }
    }

    /// <summary>
    /// A grenade that throws pieces about is heard like any other, and one that only opens isn't. Whoever is hurt by the pieces, or by what fell
    /// out of it, knows whose it was. A lamp that dazzles is held against whoever holds it, and one that goes off by itself against nobody.
    /// </summary>
    [Test]
    public async Task WhatFliesOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var place = CathedralLawsTest.Quiet(watch);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + place);
        await server.WaitPost(() => em.System<SharedGodmodeSystem>().EnableGodmode(viewer));
        foreach (var (what, loud) in new[] { ("GrenadeShrapnel", true), ("ClusterGrenade", false) })
        {
            // Nobody opens their eyes for anything on the stroke.
            Assert.That(await watch.Until(() => em.HasComponent<WGCathedralVisitorComponent>(viewer) && WGCathedralBreath.At(watch.Now) is > 3 and < 45, 90), Is.True);
            var round = new List<EntityUid>();
            await server.WaitAssertion(() =>
            {
                for (var i = 0; i < 4; i++)
                {
                    round.Add(Bring(place + new Angle(0.4 + i * Math.PI / 2).ToVec() * 1.3f));
                }

                // Whoever set it off is out of sight and hearing.
                watch.Put(viewer, place + new Vector2(0f, WGSuspicion.BlowReach + 6f));
                Assert.That(round.Select(one => Sees(watch, one)), Is.All.False);
                em.System<TriggerSystem>().Trigger(em.SpawnAttachedTo(what, At(place)), viewer);
                Assert.That(round.Select(one => Sees(watch, one)), Is.All.EqualTo(loud), $"{what} isn't as loud as it is.");
            });
            Assert.That(await watch.Until(() => round.Any(one => em.GetComponentOrNull<WGLastBlowComponent>(one)?.By == viewer), 15), Is.True, $"Nobody hurt by {what} knows whose it was.");
        }

        await server.WaitAssertion(() =>
        {
            watch.Put(viewer, place);
            watch.News.Forgive(viewer);
            var one = Bring(place + new Vector2(2f, 0f));
            var flasher = em.SpawnAttachedTo("PortableFlasher", At(place + new Vector2(1f, 1f)));
            em.System<TriggerSystem>().Trigger(flasher, viewer);
            Assert.That(em.HasComponent<FlashedComponent>(one), Is.True, "It flashes nobody.");
            Assert.That(watch.News.Suspicion(one, viewer), Is.LessThan(WGSuspicion.Hunted), "Whoever comes near a flasher is blamed for it.");
            em.DeleteEntity(flasher);

            var lamp = em.SpawnAttachedTo("LanternFlash", At(place));
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(viewer, lamp, checkActionBlocker: false), Is.True);
            Assert.That(em.System<SharedInteractionSystem>().UseInHandInteraction(viewer, lamp, checkCanInteract: false), Is.True);
            Assert.That(watch.News.Suspicion(one, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Hunted), "Nobody knows who holds the lamp that dazzles them.");
        });
        await pair.CleanReturnAsync();
        return;

        EntityCoordinates At(Vector2 at) => new(watch.Ground, watch.Centre + at);

        // Somebody with their eyes shut, who stands there for a while.
        EntityUid Bring(Vector2 at)
        {
            var table = em.System<WGTimetableSystem>();
            var line = Enumerable.Range(0, watch.Table.Table!.Beadles).First(one => !watch.Table.Gone[one] && watch.Table.Bodies[one] == null);
            var one = table.Bring((watch.Ground, watch.Table), line, At(at))!.Value;
            table.Stand(one, watch.Now, 8);
            return one;
        }
    }

    /// <summary>
    /// A sentry gun is known by its first shot and hunted like anybody. What it does is held against whoever was beside it when it was set down,
    /// also once it is gone.
    /// </summary>
    [Test]
    public async Task AGunThatStandsByItself()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (watch, viewer, pilgrim) = await Meet(pair);
        var em = watch.Ent;
        EntityUid gun = default;
        await server.WaitAssertion(() =>
        {
            // None of them is so near that it spares them.
            var at = InSightOf(watch, pilgrim, 6f).First(place => Near(watch, place, 4f).Count == 0);
            watch.Put(viewer, at + new Vector2(1f, 0f));
            var there = new EntityCoordinates(watch.Ground, watch.Centre + at);
            gun = em.SpawnAttachedTo("WeaponTurretAsmgtHostileUniversallyDeployed", there);
            Assert.That(em.System<ItemSlotsSystem>().TryInsert(gun, "gun_magazine", em.SpawnAttachedTo("MagazineAsmgtUniversal9x19mm", there), null), Is.True, "It takes no magazine.");
        });

        // Somebody comes along now and then who wasn't there to hear it.
        var there = new List<EntityUid>();
        Assert.That(await watch.Until(() =>
        {
            if (Hurt(watch, gun).Count > 0)
                return true;

            there = Near(watch, watch.At(gun), Earshot);
            return false;
        }, 90, penitent: true), Is.True, "It hurts nobody.");
        EntityUid hurt = default;
        await server.WaitAssertion(() =>
        {
            var up = Near(watch, watch.At(gun), Earshot).Intersect(there).ToList();
            Assert.That(up, Has.Count.GreaterThan(5), "Too few of them were there for this to show anything.");
            Assert.Multiple(() =>
            {
                Assert.That(up.Where(one => !Sees(watch, one)), Is.Empty, "Somebody walks on with shut eyes.");
                Assert.That(up.Where(one => watch.News.Suspicion(one, gun) < WGSuspicion.Hunted), Is.Empty, "Somebody doesn't know where the shots came from.");
                Assert.That(em.GetComponent<WGPenitentComponent>(viewer).Shunned, Is.GreaterThan(watch.Now), "The chapels don't mind what a gun of theirs does.");
                Assert.That(em.HasComponent<WGPenitentComponent>(gun), Is.False, "The gun is on the Penitent's Way.");
            });
            hurt = Hurt(watch, gun)[0];
            em.System<SharedGodmodeSystem>().EnableGodmode(hurt);
        });
        Assert.That(await watch.Until(() => !em.EntityExists(gun) || em.AllEntities<WGWatcherComponent>().Any(one => one.Comp.Beadle && watch.News.Suspicion(one, gun) >= WGSuspicion.Hunted), 90),
            Is.True, "Nobody comes for it.");
        await server.WaitAssertion(() =>
        {
            em.DeleteEntity(gun);
            Dies(watch, hurt, viewer);
        });
        await pair.CleanReturnAsync();
    }
}
