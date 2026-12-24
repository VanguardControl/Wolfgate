#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.OpenHands;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>Empty Oni hands hit and guard like a weapon, and throw only people who are open, at most three tiles and never through anything.</summary>
[TestFixture]
[TestOf(typeof(WGPersonThrowSystem))]
public sealed class OpenHandsTest
{
    private sealed record Rig(IEntityManager Entities, WGMeleeCombatSystem Combat, EntityUid Oni, EntityUid Target)
    {
        public float Hurt
        {
            get
            {
                var total = Entities.GetComponent<DamageableComponent>(Target).TotalDamage;
                return total.Float();
            }
        }

        public float X => Entities.System<SharedTransformSystem>().GetWorldPosition(Target).X;

        public bool Throw()
        {
            return Combat.TryDefend(Oni, Target, Oni, Entities.GetComponent<MeleeWeaponComponent>(Oni), true);
        }
    }

    /// <summary>An Oni, and east of them someone to throw.</summary>
    private static async Task<(Rig Rig, float Floor)> Setup(TestPair pair, int x, int? wall = null, string solid = "WallSolid")
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        Rig rig = null!;
        var floor = 0f;
        await server.WaitPost(() =>
        {
            if (wall is { } at)
            {
                for (var y = -1; y <= 1; y++)
                {
                    entMan.SpawnAttachedTo(solid, OniTestFloor.At(map, at, y));
                    entMan.SpawnAttachedTo("WallSolid", OniTestFloor.At(map, at + 1, y)); // a second hit, farther away
                }
            }

            var oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, x - 1));
            var target = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, x));
            rig = new Rig(entMan, server.System<WGMeleeCombatSystem>(), oni, target);
            floor = entMan.System<SharedTransformSystem>().GetWorldPosition(map.Grid.Owner).X;
        });
        await pair.RunTicksSync(5);
        return (rig, floor);
    }

    [Test]
    public async Task EmptyHandsHitLikeAWeapon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (rig, _) = await Setup(pair, 0);

        await pair.Server.WaitAssertion(() =>
        {
            var melee = rig.Entities.System<SharedMeleeWeaponSystem>();
            float Punch(EntityUid uid) => melee.GetDamage(uid, uid).GetTotal().Float();
            Assert.That(Punch(rig.Oni), Is.EqualTo(11f).Within(0.05f));
            // Strikes open a concussion at 0.8 of the usual line.
            var line = pair.Server.ProtoMan.Index<WolfmedWoundRulePrototype>("WGWolfmedRuleConcussion").MinDamage.Float();
            Assert.That(Punch(rig.Oni), Is.LessThan(line * 0.8f), "a light punch to the head knocks people down");
            Assert.That(rig.Combat.Stat(rig.Oni, rig.Oni, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(1f));
            Assert.That(rig.Combat.Stat(rig.Target, rig.Target, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(2f), "changed it for a Human");

            var tool = rig.Entities.SpawnAttachedTo("Crowbar", rig.Entities.GetComponent<TransformComponent>(rig.Oni).Coordinates);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickupAnyHand(rig.Oni, tool, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(Punch(rig.Oni), Is.EqualTo(5.5f).Within(0.05f), "one full hand still counted as empty");
            Assert.That(rig.Combat.Stat(rig.Oni, rig.Oni, WGMeleeStat.UnarmedGuardMultiplier), Is.EqualTo(2f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFullHandLeavesAnOrdinaryHeavyBlow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (rig, _) = await Setup(pair, -1);
        var start = 0f;

        await pair.Server.WaitAssertion(() =>
        {
            start = rig.X;
            Assert.That(rig.Combat.CurrentMode(rig.Oni, rig.Oni).ID, Is.EqualTo("WGMeleeModeThrow"));
            var tool = rig.Entities.SpawnAttachedTo("Crowbar", rig.Entities.GetComponent<TransformComponent>(rig.Oni).Coordinates);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickupAnyHand(rig.Oni, tool, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(rig.Combat.CurrentMode(rig.Oni, rig.Oni).ID, Is.EqualTo("WGMeleeModeBlunt"));
            Assert.That(rig.Throw(), Is.False, "the blow did nothing to someone upright");
        });
        await pair.RunSeconds(0.5f);

        await pair.Server.WaitAssertion(() => Assert.That(rig.X, Is.EqualTo(start).Within(0.05f), "threw them with a full hand"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADodgeSlipsAThrow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, _) = await Setup(pair, -1);
        var start = 0f;

        await server.WaitAssertion(() =>
        {
            start = rig.X;
            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            rig.Entities.GetComponent<WGMeleeCombatantComponent>(rig.Target).EvadeUntil = server.Timing.CurTime + TimeSpan.FromSeconds(1);
            Assert.That(rig.Throw(), Is.True, "the throw caught someone mid-dodge");
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() => Assert.That(rig.X, Is.EqualTo(start).Within(0.05f)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThrowsOnlyWhoIsOpenAndNotTwice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, -1);
        var start = 0f;

        await server.WaitAssertion(() =>
        {
            start = rig.X;
            Assert.That(rig.Throw(), Is.True, "a throw landed on someone up and not exposed");
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.X, Is.EqualTo(start).Within(0.05f));
            Assert.That(rig.Hurt, Is.Zero);

            // Up and guarding stops it, even for whoever is held.
            rig.Entities.System<SharedCombatModeSystem>().SetInCombatMode(rig.Target, true);
            OniTestFloor.Face(rig.Entities, rig.Target, false);
            var combatant = rig.Entities.GetComponent<WGMeleeCombatantComponent>(rig.Target);
            Assert.That(rig.Combat.TryRaiseGuard((rig.Target, combatant), false), Is.True);
            Assert.That(rig.Throw(), Is.True, "threw someone behind a guard");

            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            Assert.That(rig.Throw(), Is.False);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.X - start, Is.InRange(2f, 3.05f), "flew too far or not at all");
            Assert.That(rig.Entities.System<StandingStateSystem>().IsDown(rig.Target), Is.True, "landed on their feet");
            Assert.That(rig.Combat.IsExposed(rig.Target), Is.False, "can't guard from the floor");

            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            Assert.That(server.System<WGPersonThrowSystem>().CanThrow(rig.Oni, rig.Target), Is.False, "thrown again at once");
        });
        await pair.RunSeconds(5.5f);

        await server.WaitAssertion(() =>
        {
            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            Assert.That(server.System<WGPersonThrowSystem>().CanThrow(rig.Oni, rig.Target), Is.True, "never open to a throw again");
            Assert.That(rig.X, Is.LessThan(floor + 4f), "left the floor");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("WallSolid")]
    [TestCase("Airlock")]
    public async Task SomethingSolidStopsAndHurts(string solid)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, -1, wall: 1, solid: solid);

        await server.WaitAssertion(() =>
        {
            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            Assert.That(rig.Throw(), Is.False);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.X, Is.LessThan(floor + 1f), "went into it or through it");
            // The blow itself was only judged here, not dealt, so all of this is what stopped them.
            Assert.That(rig.Hurt, Is.GreaterThan(0f), "it didn't hurt");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsThrownOffTheDeck()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var (rig, floor) = await Setup(pair, 2);

        await server.WaitAssertion(() =>
        {
            rig.Combat.Expose(rig.Target, null, TimeSpan.FromSeconds(3));
            Assert.That(rig.Throw(), Is.False);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() => Assert.That(rig.X, Is.LessThan(floor + 4f), "thrown off the deck"));

        await pair.CleanReturnAsync();
    }
}
