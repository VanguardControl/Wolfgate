#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What a squad of beadles does about somebody it hunts.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralGarrisonSystem))]
public sealed class CathedralSquadFightTest
{
    /// <summary>
    /// Everyone in a squad goes for whoever it hunts. Those with a blade walk right up, one of them behind a shield that he lowers to strike, and those with
    /// a gun fire past them. The one in front keeps his lantern in his hand.
    /// </summary>
    [Test]
    public async Task AllOfThemCome()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var (viewer, men, _) = await watch.MeetSquad();
        var gunmen = new List<EntityUid>();
        var (shoots, stands, was) = (EntityUid.Invalid, EntityUid.Invalid, Vector2.Zero);
        await server.WaitAssertion(() =>
        {
            em.EnsureComponent<GodmodeComponent>(viewer);
            watch.NoPenitent();
            watch.Put(viewer, Before(watch, men, 8f));
            foreach (var man in men)
                watch.News.Raise(man, (viewer, em.GetComponent<WGCathedralVisitorComponent>(viewer)), 100f);

            gunmen = men.Where(man => em.AllEntities<BallisticAmmoProviderComponent>().Any(gun => em.GetComponent<TransformComponent>(gun).ParentUid == man)).ToList();
            Assert.That(gunmen, Is.Not.Empty, "Nobody carries a long gun.");
            (shoots, stands) = (gunmen.MaxBy(man => Clear(em, man, viewer, people: false)), men.First(man => !gunmen.Contains(man)));
            was = watch.At(stands);

            // Whatever this squad's fourth came with.
            var hands = em.System<SharedHandsSystem>();
            foreach (var held in hands.EnumerateHeld(men[3]).ToArray())
                em.DeleteEntity(held);
            foreach (var item in new[] { "WGBeadleFlail", "WGBeadleShield" })
                Assert.That(hands.TryPickupAnyHand(men[3], em.SpawnAtPosition(item, em.GetComponent<TransformComponent>(men[3]).Coordinates), checkActionBlocker: false), Is.True);
            Assert.That(Clear(em, shoots, viewer, people: false), Is.True, "There is a wall between them.");
        });

        // One of their own in front of them is no reason to wait. The answer is kept for the tick, so it is asked on a later one.
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() =>
        {
            watch.Put(stands, (watch.At(shoots) + watch.At(viewer)) / 2f);
            Assert.That(Clear(em, shoots, viewer), Is.False, "He isn't in the way.");
            Assert.That(em.System<MobCombatSystem>().HasClearShot(shoots, viewer), Is.True, "They take him for an obstacle.");
            watch.Put(stands, was);
        });

        var nearest = men.ToDictionary(man => man, _ => float.MaxValue);
        var (covered, struck, swung) = (false, false, TimeSpan.Zero);
        int Shots() => gunmen.Sum(man => Aims(em, man).Shots);
        var came = false;
        for (var tick = 0; tick < 30 * 30 && !came; tick += 3)
        {
            await server.WaitPost(() =>
            {
                watch.NoPenitent();
                foreach (var man in men)
                    nearest[man] = MathF.Min(nearest[man], (watch.At(man) - watch.At(viewer)).Length());
                var fights = em.GetComponent<WGMeleeCombatantComponent>(men[3]);
                var off = (watch.At(men[3]) - watch.At(viewer)).Length();
                covered |= fights.Guarding && off > 3.5f;
                var flail = em.System<SharedHandsSystem>().EnumerateHeld(men[3]).Select(em.GetComponentOrNull<MeleeWeaponComponent>).FirstOrDefault(held => held != null);
                struck |= !fights.Guarding && off < 2.6f && swung != TimeSpan.Zero && flail?.NextAttack > swung;
                swung = flail?.NextAttack ?? swung;
                came = struck && Shots() >= 3 && men.Except(gunmen).All(man => nearest[man] < 2.6f);
            });
            await pair.RunTicksSync(3);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(came, Is.True,
                $"They don't all fight: {Shots()} shots, he struck {struck}, {string.Join("; ", men.Select(man => $"{watch.Doing(man, viewer)}, {nearest[man]:0.0} at the nearest"))}.");
            Assert.That(covered, Is.True, "He doesn't come behind his shield.");
            var held = em.System<SharedHandsSystem>().EnumerateHeld(men[0]).ToList();
            Assert.That(held.Any(em.HasComponent<WGBeadleLanternComponent>) && held.Any(em.HasComponent<MeleeWeaponComponent>), Is.True, $"He has put something down: {watch.Doing(men[0], viewer)}.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A squad that is fired at from further off than it can see goes up to whoever it was, without the bell. So does one that stands waiting near by.</summary>
    [Test]
    public async Task ShotAtFromAfarTheyCome()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;

        // Early in a breath, or the bell would send them in anyway.
        EntityUid viewer = default;
        var men = new List<EntityUid>();
        var squad = -1;
        for (var tries = 0; tries < 6; tries++)
        {
            Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 3 and < 12, 80), Is.True);
            (viewer, men, squad) = await watch.MeetSquad();
            if (WGCathedralBreath.At(watch.Now) < 35)
                break;
        }

        var gun = EntityUid.Invalid;
        var (mine, waits) = (watch.Garrison.Squads[squad], watch.Garrison.Squads.First(one => one.Index != squad && one is { Errand: null, Order: null }));
        var began = watch.Now;
        await server.WaitAssertion(() =>
        {
            Assert.That(WGCathedralBreath.At(began), Is.LessThan(40), "The bell is too near.");
            Assert.That(mine.Met, Is.Null, "They have met somebody already.");
            em.EnsureComponent<GodmodeComponent>(viewer);
            watch.Put(viewer, Before(watch, men, 13f));
            gun = em.SpawnAtPosition("WeaponPistolMk58", em.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(viewer, gun, checkActionBlocker: false), Is.True);
            waits.Errand = new WGBeadleErrand
            {
                To = watch.Centre + watch.At(viewer), From = watch.Centre + watch.At(viewer), Short = watch.Centre + watch.At(viewer),
                Stage = WGErrandStage.Stand, Due = began + TimeSpan.FromMinutes(5),
            };
        });

        var (fired, nearest, stood) = (0, float.MaxValue, false);
        var next = TimeSpan.Zero;
        for (var tick = 0; tick < 30 * 30 && nearest > 2.6f; tick += 5)
        {
            await server.WaitPost(() =>
            {
                watch.NoPenitent();
                var near = watch.Men(squad).MinBy(man => (watch.At(man) - watch.At(viewer)).Length());
                nearest = (watch.At(near) - watch.At(viewer)).Length();
                stood |= mine.Errand?.Stage == WGErrandStage.Stand;
                if (fired >= 6 || watch.Now < next)
                    return;

                next = watch.Now + TimeSpan.FromSeconds(0.7);
                var gone = em.GetComponent<GunComponent>(gun).LastFire;
                em.System<SharedGunSystem>().AttemptShoot(viewer, gun, em.GetComponent<GunComponent>(gun), em.GetComponent<TransformComponent>(near).Coordinates, near);
                if (em.GetComponent<GunComponent>(gun).LastFire != gone)
                    fired++;
                else if (fired == 0)
                    em.System<SharedInteractionSystem>().UseInHandInteraction(viewer, gun, checkUseDelay: false);
            });
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(fired, Is.GreaterThan(0), "The gun never went off.");
            Assert.That(nearest, Is.LessThan(2.6f), $"They don't come: {mine.Errand?.Stage}, met {mine.Met}, {string.Join("; ", watch.Men(squad).Select(man => watch.Doing(man, viewer)))}.");
            Assert.That(Math.Floor(watch.Now.TotalSeconds / WGCathedralBreath.Length), Is.EqualTo(Math.Floor(began.TotalSeconds / WGCathedralBreath.Length)), "It took them until the bell.");
            Assert.That(stood, Is.False, "They stop and wait for the bell.");
            Assert.That(waits.Errand?.Stage, Is.Not.EqualTo(WGErrandStage.Stand), "Those who stand near by go on waiting.");
        });
        await pair.CleanReturnAsync();
    }

    private static MobAimComponent Aims(IEntityManager em, EntityUid man) => em.GetComponent<MobAimComponent>(man);

    /// <summary>Whether nothing that stops a round is between the two, with or without the people there.</summary>
    private static bool Clear(IEntityManager em, EntityUid man, EntityUid viewer, bool people = true) =>
        em.System<SharedInteractionSystem>().InRangeUnobstructed(man, viewer, 20f, MobCoverSystem.BulletMask, people ? null : em.HasComponent<MobStateComponent>);

    /// <summary>A place so many tiles from the middle of a squad that most of them have a clear shot at.</summary>
    private static Vector2 Before(CathedralNewsTest.Watch watch, List<EntityUid> men, float off)
    {
        var em = watch.Ent;
        var map = em.GetComponent<TransformComponent>(watch.Ground).MapID;
        var middle = men.Aggregate(Vector2.Zero, (sum, man) => sum + watch.At(man)) / men.Count;
        return Enumerable.Range(0, 64).Select(i => middle + new Angle(i * Math.PI / 32).ToVec() * off)
            .MaxBy(place => men.Count(man => em.System<SharedInteractionSystem>().InRangeUnobstructed(new MapCoordinates(watch.Centre + place, map),
                new MapCoordinates(watch.Centre + watch.At(man), map), 40f, CollisionGroup.Opaque | CollisionGroup.BulletImpassable, em.HasComponent<MobStateComponent>)));
    }
}
