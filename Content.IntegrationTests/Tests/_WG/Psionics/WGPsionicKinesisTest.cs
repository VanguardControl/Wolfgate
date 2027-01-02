using System;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Kinesis: Grip, Pull, Wrest, Lift with Slam, and Crush.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicKinesisSystem))]
public sealed class WGPsionicKinesisTest
{
    private const string Kinesis = "WGPsionicKinesis";
    private const string Gun = "WeaponPistolMk58";

    [Test]
    public async Task GripHoldsLooseThingsAndNeverAStandingPerson()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var kinesis = server.System<WGPsionicKinesisSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 500f), map.MapId));
            var other = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(502f, 500f), map.MapId));
            var bar = entMan.Spawn("Crowbar", new MapCoordinates(new Vector2(501f, 501f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Kinesis).Value;
            psionics.SetHolds(ent, 2);

            Assert.That(psionics.TryCast(ent, "WGPsionicGrip", other, null), Is.False, "Grip took a standing person.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2));
            Assert.That(psionics.TryCast(ent, "WGPsionicGrip", bar, null), "Grip couldn't hold a crowbar.");
            Assert.That(kinesis.Gripping(mob), Is.EqualTo(bar));
            Assert.That(entMan.HasComponent<WGPsionicGrippedComponent>(bar));
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));

            kinesis.ReleaseGrip(mob, true);
            Assert.That(kinesis.Gripping(mob), Is.Null);
            Assert.That(entMan.HasComponent<WGPsionicGrippedComponent>(bar), Is.False);
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(other);
            entMan.DeleteEntity(bar);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GripCarriesSomeoneLyingDownUntilTheyStand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var kinesis = server.System<WGPsionicKinesisSystem>();
        var standing = server.System<StandingStateSystem>();
        EntityUid mob = default, friend = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(600f, 500f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(603f, 500f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Kinesis).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicGrip", friend, null), Is.False, "Grip took a standing person.");
            Assert.That(standing.Down(friend), "They wouldn't lie down.");
            Assert.That(psionics.TryCast(ent, "WGPsionicGrip", friend, null), "Grip refused someone lying down.");
            Assert.That(kinesis.Gripping(mob), Is.EqualTo(friend));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(kinesis.Gripping(mob), Is.EqualTo(friend), "Grip let go of someone still lying down.");
            Assert.That(standing.Stand(friend, force: true));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(kinesis.Gripping(mob), Is.Null, "Grip kept hold of someone back on their feet.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(friend);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GripTakesAnybodyWhoIsDownWhateverPutThemThere()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var kinesis = server.System<WGPsionicKinesisSystem>();
        EntityUid mob = default;
        var down = new Dictionary<string, EntityUid>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(700f, 500f), map.MapId));
            psionics.MakePsion(mob, 1, Kinesis);
            foreach (var why in new[] { "resting", "knocked down", "asleep", "critical", "dead" })
            {
                down[why] = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(701f + down.Count, 501f), map.MapId));
            }

            server.System<StandingStateSystem>().Down(down["resting"]);
            Assert.That(server.System<SharedStunSystem>().TryKnockdown(down["knocked down"], TimeSpan.FromMinutes(1), true));
            Assert.That(server.System<SleepingSystem>().TrySleeping(down["asleep"]));
            server.System<MobStateSystem>().ChangeMobState(down["critical"], MobState.Critical);
            server.System<MobStateSystem>().ChangeMobState(down["dead"], MobState.Dead);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var ent = (mob, entMan.GetComponent<WGPsionComponent>(mob));
            foreach (var (why, person) in down)
            {
                psionics.SetHolds(ent, 2);
                Assert.That(psionics.TryCast(ent, "WGPsionicGrip", person, null), $"the shallowest Esper couldn't lift somebody {why}.");
                Assert.That(kinesis.Gripping(mob), Is.EqualTo(person));
                kinesis.ReleaseGrip(mob, false);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFlungThingHurtsWhoeverItHitsByItsWeight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var kinesis = server.System<WGPsionicKinesisSystem>();
        var hurt = new List<float>();
        var masses = new List<float>();
        var row = 0;

        foreach (var thing in new[] { "Crowbar", "CrateGenericSteel" })
        {
            row++;
            EntityUid mob = default, foe = default, item = default;
            var before = 0f;
            await server.WaitAssertion(() =>
            {
                server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
                mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(700f, 500f + row * 20f), map.MapId));
                item = entMan.Spawn(thing, new MapCoordinates(new Vector2(701.5f, 500f + row * 20f), map.MapId));
                foe = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(705f, 500f + row * 20f), map.MapId));
                var ent = psionics.MakePsion(mob, 6, Kinesis).Value;
                psionics.SetHolds(ent, 6);
                Assert.That(psionics.TryCast(ent, "WGPsionicGrip", item, null), $"Grip couldn't hold {thing}.");
                before = entMan.GetComponent<DamageableComponent>(foe).TotalDamage.Float();
                var body = entMan.GetComponent<PhysicsComponent>(item);
                masses.Add(body.Mass);
                // Swung toward them, then let go.
                server.System<SharedPhysicsSystem>().SetLinearVelocity(item, new Vector2(kinesis.CarrySpeed(item, body.Mass, 14f), 0f), body: body);
                kinesis.ReleaseGrip(mob, true);
            });

            await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
            await server.WaitAssertion(() =>
            {
                hurt.Add(entMan.GetComponent<DamageableComponent>(foe).TotalDamage.Float() - before);
                Assert.That(hurt[^1], Is.GreaterThan(0f), $"{thing} flew past or did nothing.");
                entMan.DeleteEntity(mob);
                entMan.DeleteEntity(foe);
                entMan.DeleteEntity(item);
            });
        }

        Assert.That(masses[1], Is.GreaterThan(masses[0]));
        Assert.That(hurt[1], Is.GreaterThan(hurt[0]), "A crate hurt no more than a crowbar.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PullBringsThemToTheFeetAndDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var mob = EntityUid.Invalid;
        var target = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-500f, 500f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-495f, 500f), map.MapId));
            var ent = psionics.MakePsion(mob, 2, Kinesis).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicPull", target, null), "Pull was refused.");
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(entMan.HasComponent<KnockedDownComponent>(target), "Pull didn't knock them down.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
        await server.WaitAssertion(() =>
        {
            var distance = (transforms.GetWorldPosition(target) - transforms.GetWorldPosition(mob)).Length();
            Assert.That(distance, Is.LessThan(1.6f), "Pull didn't bring them to the psion.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WrestTakesWeapons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hands = server.System<SharedHandsSystem>();
        var kinesis = server.System<WGPsionicKinesisSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, -500f), map.MapId));
            var ent = psionics.MakePsion(mob, 4, Kinesis).Value;
            Assert.That(psionics.Capacity(ent.Comp), Is.EqualTo(4));

            // On a person: 3 Holds, and the weapon is in the psion's hand.
            var armed = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(503f, -500f), map.MapId));
            var gun = entMan.Spawn(Gun, new MapCoordinates(new Vector2(503f, -500f), map.MapId));
            Assert.That(hands.TryPickupAnyHand(armed, gun));
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, "WGPsionicWrest", armed, null), "Wrest on a person was refused.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1), "Wrest on a person should cost three.");
            Assert.That(hands.IsHolding(mob, gun), "the weapon didn't come to the psion's hand.");
            Assert.That(psionics.TryCast(ent, "WGPsionicWrest", armed, null), Is.False);

            // On a spot: every Hold, and one weapon for each past the second, nearest first.
            var spot = new MapCoordinates(new Vector2(500f, -510f), map.MapId);
            var people = new List<EntityUid>();
            for (var i = 0; i < 3; i++)
            {
                var person = entMan.Spawn("MobHuman", spot.Offset(new Vector2(1f + i, 0f)));
                var weapon = entMan.Spawn(Gun, spot.Offset(new Vector2(1f + i, 0f)));
                Assert.That(hands.TryPickupAnyHand(person, weapon));
                people.Add(person);
            }

            psionics.SetHolds(ent, 4);
            var at = server.System<SharedTransformSystem>().ToCoordinates(spot);
            Assert.That(psionics.TryCast(ent, "WGPsionicWrest", null, at), "Wrest on a spot was refused.");
            Assert.That(ent.Comp.Holds, Is.Zero, "Wrest on a spot should spend everything.");
            Assert.That(kinesis.FindWeapon(people[0], 8f), Is.Null, "the nearest kept their weapon.");
            Assert.That(kinesis.FindWeapon(people[1], 8f), Is.Null, "the second nearest kept their weapon.");
            Assert.That(kinesis.FindWeapon(people[2], 8f), Is.Not.Null, "four Holds disarmed three.");

            psionics.SetHolds(ent, 4);
            var empty = server.System<SharedTransformSystem>().ToCoordinates(new MapCoordinates(new Vector2(520f, -500f), map.MapId));
            Assert.That(psionics.TryCast(ent, "WGPsionicWrest", null, empty), Is.False, "Wrest on an empty spot went through.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(4), "a refused Wrest kept its Holds.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LiftHoldsThenLetsDownAndSlamCutsItShort()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var mob = EntityUid.Invalid;
        var target = EntityUid.Invalid;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-500f, -500f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-497f, -500f), map.MapId));
            ent = psionics.MakePsion(mob, 4, Kinesis).Value;
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, "WGPsionicSlam", null, null), Is.False, "Slam went through with nobody lifted.");
            Assert.That(psionics.TryCast(ent, "WGPsionicThrow", null, entMan.GetComponent<TransformComponent>(mob).Coordinates), Is.False,
                "Throw went through with nobody lifted.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(4));
            Assert.That(psionics.TryCast(ent, "WGPsionicLift", target, null), "Lift was refused.");
            Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target));
            Assert.That(blocker.CanMove(target), Is.False, "a lifted person can still move.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target), "Lift let go early."));

        await pair.RunTicksSync((int) (server.Timing.TickRate * 3f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target), Is.False, "Lift never let them down.");
            Assert.That(blocker.CanMove(target), "a let-down person still can't move.");

            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, "WGPsionicLift", target, null));
            Assert.That(psionics.TryCast(ent, "WGPsionicSlam", null, null), "Slam was refused while lifting.");
            Assert.That(ent.Comp.Holds, Is.Zero, "Slam charged for a Lift that was already paid.");
            Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target), Is.False, "Slam didn't end the Lift.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(target), "Slam didn't knock them down.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlamLiftsWhoeverIsStandingAndBringsThemDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid mob = default, target = default;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-500f, -600f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-497f, -600f), map.MapId));
            ent = psionics.MakePsion(mob, 4, Kinesis).Value;
            psionics.SetHolds(ent, 3);
            Assert.That(psionics.TryCast(ent, "WGPsionicSlam", target, null), Is.False, "a Slam from standing costs a Lift as well.");
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, "WGPsionicSlam", target, null), "Slam didn't lift them first.");
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target), "They never left the floor.");
            Assert.That(entMan.GetComponent<DamageableComponent>(target).TotalDamage.Float(), Is.Zero);
        });

        await PoolManager.WaitUntil(server, () => entMan.HasComponent<KnockedDownComponent>(target), maxTicks: 120);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicLiftedComponent>(target), Is.False, "Slam let them hang.");
            Assert.That(entMan.GetComponent<DamageableComponent>(target).TotalDamage.Float(), Is.GreaterThan(5f), "The floor didn't hurt.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThrowPutsThemDownAndHurtsWhoeverAndWhateverTheyHit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        EntityUid clear = default, walled = default, thrown = default, bystander = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            clear = Throw(600f, out _);
            walled = Throw(620f, out var wall);
            entMan.Spawn("WallSolid", wall);
            thrown = Throw(640f, out var way);
            bystander = entMan.Spawn("MobHuman", way);
            Assert.That(entMan.HasComponent<KnockedDownComponent>(clear), "Throw left them on their feet.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5f));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(transforms.GetWorldPosition(clear).X, Is.InRange(506.5f, 509.5f), "They didn't land where they were thrown.");
                Assert.That(Hurt(clear), Is.LessThan(2f), "An empty floor shouldn't hurt like a wall.");
                Assert.That(Hurt(walled), Is.GreaterThan(5f), "The wall didn't hurt.");
                Assert.That(Hurt(thrown), Is.GreaterThan(5f), "Hitting somebody didn't hurt them.");
                Assert.That(Hurt(bystander), Is.GreaterThan(5f), "Being hit by somebody didn't hurt.");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(bystander), "Whoever they hit stayed standing.");
            });
        });

        await pair.CleanReturnAsync();
        return;

        float Hurt(EntityUid uid) => entMan.GetComponent<DamageableComponent>(uid).TotalDamage.Float();

        // Somebody lifted two tiles from the Esper and thrown six further on. Something can stand three tiles along the way.
        EntityUid Throw(float y, out MapCoordinates way)
        {
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, y), map.MapId));
            var target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(502f, y), map.MapId));
            way = new MapCoordinates(new Vector2(505f, y), map.MapId);
            var ent = psionics.MakePsion(mob, 4, Kinesis).Value;
            psionics.SetHolds(ent, 4);
            Assert.That(psionics.TryCast(ent, "WGPsionicLift", target, null));
            Assert.That(psionics.TryCast(ent, "WGPsionicThrow", null, transforms.ToCoordinates(new MapCoordinates(new Vector2(508f, y), map.MapId))));
            return target;
        }
    }

    [Test]
    public async Task CrushHurtsOverTimeAndBreaks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var mob = EntityUid.Invalid;
        var target = EntityUid.Invalid;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(0f, 600f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(3f, 600f), map.MapId));
            ent = psionics.MakePsion(mob, 6, Kinesis).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicCrush", target, null), "Crush was refused.");
            Assert.That(ent.Comp.Holds, Is.Zero);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 3.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicCrushedComponent>(target), "Crush ended early.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(target), "Crush didn't pin them.");
            Assert.That(entMan.GetComponent<DamageableComponent>(target).TotalDamage.Float(), Is.GreaterThan(5f), "Crush didn't hurt.");
            transforms.SetWorldPosition(mob, new Vector2(-1f, 600f));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicCrushedComponent>(target), Is.False, "moving didn't break the Crush.");
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicCrush", target, null), "a second Crush was refused.");
            var hit = new DamageSpecifier(server.ProtoMan.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt"), 5);
            server.System<DamageableSystem>().TryChangeDamage(mob, hit);
            Assert.That(entMan.HasComponent<WGPsionicCrushedComponent>(target), Is.False, "a hit on the psion didn't break the Crush.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }
}
