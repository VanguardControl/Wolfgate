using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Stasis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Stasis: shots stop at Catch, Barrier soaks then breaks, Hold freezes and lets go, Stop holds rounds and Return sends them back.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicStasisSystem))]
public sealed class WGPsionicStasisTest
{
    private const string Stasis = "WGPsionicStasis";
    private const string Round = "Bullet9x19mmFMJ";
    private const string Rocket = "BulletRocket";

    private static float Hurt(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).TotalDamage.Float();
    }

    /// <summary>Fires one round from the shooter at a target, as a gun would.</summary>
    private static EntityUid Fire(IEntityManager entMan, EntityUid shooter, EntityUid target, string proto = Round)
    {
        var xforms = entMan.System<SharedTransformSystem>();
        var from = xforms.GetMapCoordinates(shooter);
        var direction = Vector2.Normalize(xforms.GetMapCoordinates(target).Position - from.Position);
        var round = entMan.Spawn(proto, from.Offset(direction * 0.6f));
        entMan.System<SharedGunSystem>().ShootProjectile(round, direction, Vector2.Zero, shooter, shooter, 20f);
        return round;
    }

    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, TestMapData Map)> Start()
    {
        var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
            pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir()));
        return (pair, map);
    }

    [Test]
    public async Task CatchStopsTheNextShotThenDropsIt()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid mob = default, shooter = default, round = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 300f), map.MapId));
            shooter = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(296f, 300f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Stasis).Value;
            psionics.SetHolds(ent, 1);
            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null), "Catch was refused.");
            round = Fire(entMan, shooter, mob);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicCaughtComponent>(round), "the shot wasn't caught.");
            var gap = (server.System<SharedTransformSystem>().GetMapCoordinates(round).Position - new Vector2(300f, 300f)).Length();
            Assert.That(gap, Is.InRange(0.3f, 1f), "the shot didn't stop a hand's breadth away.");
            Assert.That(entMan.GetComponent<PhysicsComponent>(round).LinearVelocity.Length(), Is.LessThan(0.01f));
            Assert.That(entMan.HasComponent<WGPsionicCatchComponent>(mob), Is.False, "one Catch took more than one shot.");
            Assert.That(Hurt(entMan, mob), Is.Zero, "the caught shot did damage.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(!entMan.EntityExists(round) || !entMan.HasComponent<WGPsionicCaughtComponent>(round), "the shot never dropped.");
            Assert.That(!entMan.EntityExists(round) || entMan.GetComponent<ProjectileComponent>(round).ProjectileSpent, "a dropped shot is still live.");
            Assert.That(Hurt(entMan, mob), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rocket goes off on the first thing it touches and reaches well ahead of its own middle, so the field has to meet
    /// its nose. Left hanging, it touches nobody, not even the psion it stopped in front of.
    /// </summary>
    [Test]
    public async Task ACaughtRocketNeverGoesOff()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid mob = default, rocket = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, 300f), map.MapId));
            var shooter = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-306f, 300f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Stasis).Value;
            psionics.SetHolds(ent, 1);
            Assert.That(psionics.TryCast(ent, "WGPsionicCatch", null, null), "Catch was refused.");
            rocket = Fire(entMan, shooter, mob, Rocket);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicCaughtComponent>(rocket), "the rocket wasn't caught.");
            Assert.That(Hurt(entMan, mob), Is.Zero, "the caught rocket did damage.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(!entMan.EntityExists(rocket) || entMan.GetComponent<ProjectileComponent>(rocket).ProjectileSpent, "the rocket is still live.");
            Assert.That(Hurt(entMan, mob), Is.Zero, "the rocket went off as it dropped.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BarrierSoaksItsAmountThenBreaks()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var stasis = server.System<WGPsionicStasisSystem>();
        EntityUid mob = default, shooter = default;
        var ticks = (int) (server.Timing.TickRate * 0.6f);

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, 300f), map.MapId));
            shooter = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-304f, 300f), map.MapId));
            psionics.MakePsion(mob, 2, Stasis);
            stasis.RaiseBarrier(mob, Color.White, TimeSpan.FromSeconds(20), 30f, 0.8f);
            Fire(entMan, shooter, mob);
        });

        await pair.RunTicksSync(ticks);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGPsionicBarrierComponent>(mob, out var barrier), "one shot broke a 30-point barrier.");
            Assert.That(barrier!.Amount, Is.EqualTo(6f).Within(0.5f), "the barrier didn't soak the shot's 24.");
            Assert.That(Hurt(entMan, mob), Is.Zero, "a shot went through the barrier.");
            Fire(entMan, shooter, mob);
        });

        await pair.RunTicksSync(ticks);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicBarrierComponent>(mob), Is.False, "the spent barrier didn't break.");
            Assert.That(Hurt(entMan, mob), Is.Zero, "the shot that broke it went through.");
            Fire(entMan, shooter, mob);
        });

        await pair.RunTicksSync(ticks);
        await server.WaitAssertion(() =>
            Assert.That(Hurt(entMan, mob), Is.GreaterThan(0f), "with the barrier gone, a shot should land."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoldFreezesAndLetsGoOnTime()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        EntityUid mob = default, target = default, shooter = default, round = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, -300f), map.MapId));
            target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, -300f), map.MapId));
            shooter = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(302f, -305f), map.MapId));
            var ent = psionics.MakePsion(mob, 4, Stasis).Value;
            psionics.SetHolds(ent, 3);
            Assert.That(psionics.TryCast(ent, "WGPsionicHold", target, null), "Hold was refused.");
            Assert.That(entMan.HasComponent<WGPsionicHeldComponent>(target));
            Assert.That(blocker.CanMove(target), Is.False, "a held body can move.");

            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(target, new DamageSpecifier(blunt, 10));
            Assert.That(Hurt(entMan, target), Is.Zero, "a held body took a blow.");
            round = Fire(entMan, shooter, target);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicCaughtComponent>(round), "a round didn't stop at the held body's skin.");
            Assert.That(Hurt(entMan, target), Is.Zero);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 4f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicHeldComponent>(target), Is.False, "the hold didn't end.");
            Assert.That(blocker.CanMove(target), "a released body still can't move.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Shots fired inside a dome, the psion's and a friend's, fly out of it. It never held them, so Return has none of them.</summary>
    [Test]
    public async Task ShotsFromInsideADomeGoOutAndStayOut()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid mob = default, friend = default, west = default, south = default;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, -300f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, -301f), map.MapId));
            west = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-306f, -300f), map.MapId));
            south = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, -306f), map.MapId));
            ent = psionics.MakePsion(mob, 6, Stasis).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicStop", null, null), "Stop was refused.");
            Fire(entMan, mob, west);
            Fire(entMan, friend, south);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPsionicCaughtComponent>(), Is.Zero, "the dome held a shot from inside.");
            Assert.That(Hurt(entMan, west), Is.GreaterThan(0f), "the psion's own shot didn't get out.");
            Assert.That(Hurt(entMan, south), Is.GreaterThan(0f), "a friend's shot didn't get out.");
            Assert.That(psionics.TryCast(ent, "WGPsionicReturn", null, null), "Return was refused with a dome up.");
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(Hurt(entMan, mob), Is.Zero, "the psion's own shot came back.");
            Assert.That(Hurt(entMan, friend), Is.Zero, "a friend's shot came back.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StopHoldsRoundsAndReturnSendsThemBack()
    {
        var (pair, map) = await Start();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid mob = default, shooter = default, round = default;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-300f, -300f), map.MapId));
            shooter = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-306f, -300f), map.MapId));
            ent = psionics.MakePsion(mob, 6, Stasis).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicReturn", null, null), Is.False, "Return worked with no dome.");
            Assert.That(psionics.TryCast(ent, "WGPsionicStop", null, null), "Stop was refused.");
            round = Fire(entMan, shooter, mob);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGPsionicCaughtComponent>(round, out var caught), "the dome didn't stop the round.");
            Assert.That(caught!.Field, Is.Not.Null);
            var gap = (server.System<SharedTransformSystem>().GetMapCoordinates(round).Position - new Vector2(-300f, -300f)).Length();
            Assert.That(gap, Is.InRange(1.3f, 2.1f), "the round didn't stop just inside the dome's edge.");
            Assert.That(psionics.TryCast(ent, "WGPsionicReturn", null, null), "Return was refused with a dome up.");
            Assert.That(entMan.HasComponent<WGPsionicCaughtComponent>(round), Is.False);
            Assert.That(entMan.GetComponent<ProjectileComponent>(round).Shooter, Is.EqualTo(mob), "a returned round isn't the psion's.");
            Assert.That(entMan.System<SharedPhysicsSystem>().GetMapLinearVelocity(round).X, Is.LessThan(-1f), "the round didn't turn back.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Hurt(entMan, shooter), Is.GreaterThan(0f), "the returned round didn't reach its shooter.");
            Assert.That(Hurt(entMan, mob), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }
}
