#nullable enable
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.RaceCanine;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceOni.Ring;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Ring;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>Two people in a ring tire each other and leave no wounds, and everything else about a fight stays real.</summary>
[TestFixture]
[TestOf(typeof(WGOniRingSystem))]
public sealed class RingTest
{
    private const string TitleOffer = "WGOniRingOfferTitle";
    private const string CarryOffer = "WGOniRingOfferCarry";

    /// <summary>A Human's player calls an Oni through the menu, wins when the Oni steps out, and wears a title until they click it away.</summary>
    [Test]
    public async Task APlayerWinsATitle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, "MobHuman");
        var forfeits = server.System<WGOniForfeitSystem>();
        await OniTestClient.Enter(pair, human);

        await OniTestClient.Pick<Verb>(pair, oni, "wg-oni-ring-verb-title");
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniRingCallerComponent>(human), Is.True, "no ring was drawn");
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(oni), Is.False, "it began without a yes");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(oni, TitleOffer), Is.True);
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(oni), Is.True);
            Assert.That(entMan.GetComponent<WGOniBoutComponent>(oni).Live, Is.False, "the bell came before the bows");
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGOniBoutComponent>(oni).Live, Is.True, "no bell");
            var tired = entMan.GetComponent<StaminaComponent>(human).StaminaDamage;
            Punch(entMan, oni, human);
            Assert.Multiple(() =>
            {
                Assert.That(Hurt(entMan, human), Is.Zero, "a wound in the ring");
                Assert.That(entMan.GetComponent<StaminaComponent>(human).StaminaDamage, Is.GreaterThan(tired), "a blow cost nothing");
                Assert.That(server.System<WGMeleeCombatSystem>().TryStartWindup(oni, oni), Is.False, "an Oni used both hands against a Human");
            });

            entMan.System<SharedTransformSystem>().SetCoordinates(oni, OniTestFloor.At(map, -3));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGOniForfeitDueComponent>(human).Loser, Is.EqualTo(oni), "stepping out didn't lose it");
            Assert.That(forfeits.TrySetTitle(human, "Adm1n", out var error), Is.False, "took a title the job rules refuse");
            Assert.That(error, Is.Not.Null.And.Not.Empty);
            Assert.That(forfeits.TrySetTitle(human, "[bold]Best[/bold]", out _), Is.False, "took markup");
            Assert.That(forfeits.TrySetTitle(oni, "Horse Tamer", out _), Is.False, "the loser took it");
            Assert.That(forfeits.TrySetTitle(human, "  Horse   Tamer ", out _), Is.True);
            Assert.That(entMan.GetComponent<WGOniTitleComponent>(human).Title, Is.EqualTo("Horse Tamer"));
            Assert.That(entMan.GetComponent<WGOniTitleComponent>(human).Until - server.Timing.CurTime, Is.EqualTo(TimeSpan.FromMinutes(10)).Within(TimeSpan.FromSeconds(1)));
            Assert.That(entMan.HasComponent<WGOniForfeitOwedComponent>(oni), Is.False, "still owed");
        });

        await OniTestClient.ClickAlert(pair, "WGOniTitleWon");
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniTitleComponent>(human), Is.False, "the wearer can't take it off"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnOutsidersBlowIsRealAndStopsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, "MobHuman");
        await Fight(pair, oni, human);

        await server.WaitAssertion(() =>
        {
            var third = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1, 1));
            Punch(entMan, third, human);
            Assert.That(Hurt(entMan, human), Is.GreaterThan(0f), "the ring protected from someone outside it");
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(human), Is.False, "the bout went on");
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(oni), Is.False);
            Assert.That(entMan.HasComponent<WGOniForfeitOwedComponent>(human), Is.False, "someone lost by it");

            var before = Hurt(entMan, human);
            Punch(entMan, oni, human);
            Assert.That(Hurt(entMan, human), Is.GreaterThan(before), "the ring still protects after it was called off");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARealWeaponEndsItAndCuts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, "MobHuman");
        await Fight(pair, oni, human);

        await server.WaitAssertion(() =>
        {
            // In the same tick, before anything has noticed the knife.
            var knife = entMan.SpawnAttachedTo("CombatKnife", OniTestFloor.At(map, 0));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(oni, knife, checkActionBlocker: false, animate: false), Is.True);
            entMan.System<SharedCombatModeSystem>().SetInCombatMode(oni, true);
            var blade = entMan.GetComponent<MeleeWeaponComponent>(knife);
            blade.NextAttack = server.Timing.CurTime; // drawing it takes a moment, which isn't what this is about
            Assert.That(entMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(oni, knife, blade, human), Is.True);
            Assert.That(Hurt(entMan, human), Is.GreaterThan(0f), "a knife was made harmless by the ring");
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(human), Is.False, "the bout went on");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DrawingAWeaponIsEnough()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, human) = await Setup(pair, "MobHuman");
        await Fight(pair, oni, human);

        await server.WaitPost(() =>
        {
            var gun = entMan.SpawnAttachedTo("WeaponPistolMk58", OniTestFloor.At(map, 1));
            server.System<SharedHandsSystem>().TryPickupAnyHand(human, gun, checkActionBlocker: false, animate: false);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(oni), Is.False);
            Assert.That(entMan.HasComponent<WGOniForfeitDueComponent>(oni), Is.False, "somebody won by it");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Two Oni may use everything they have. The loser can refuse, and the same two wait for the next one.</summary>
    [Test]
    public async Task TwoOniAndARefusedForfeit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, one, two) = await Setup(pair, "MobOni");
        await CanineTestPlayers.Play(pair, one, two);
        await Fight(pair, one, two);

        await server.WaitAssertion(() =>
        {
            entMan.System<SharedCombatModeSystem>().SetInCombatMode(one, true);
            Assert.That(server.System<WGMeleeCombatSystem>().TryStartWindup(one, one), Is.True, "held back against another Oni");
            // Run dry.
            var stamina = entMan.GetComponent<StaminaComponent>(two);
            stamina.StaminaDamage = stamina.CritThreshold - 1f;
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniForfeitOwedComponent>(two), Is.True, "running dry didn't lose it");
            var refuse = new WGOniRefuseForfeitAlertEvent();
            entMan.EventBus.RaiseLocalEvent(two, refuse);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGOniForfeitRefusedComponent>(two), Is.True, "nobody can see that they refused");
                Assert.That(entMan.HasComponent<WGOniForfeitOwedComponent>(two), Is.False);
                Assert.That(entMan.HasComponent<WGOniForfeitDueComponent>(one), Is.False);
            });
        });
        // Past the moment in which blows on their way stay harmless.
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            entMan.GetComponent<StaminaComponent>(two).StaminaDamage = 0f;
            entMan.GetComponent<StaminaComponent>(one).StaminaDamage = 0f;
            Assert.That(entMan.HasComponent<WGOniBoutComponent>(two), Is.False, "they protect each other for good");
            Assert.That(server.System<WGOniRingSystem>().TryCall(one, two, WGOniForfeit.Serve), Is.False, "the same two again at once");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An Oni and someone beside them, with short waits.</summary>
    private static async Task<(TestMapData Map, EntityUid Oni, EntityUid Other)> Setup(TestPair pair, string other)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        EntityUid oni = default, second = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            second = OniTestFloor.Body(entMan, other, OniTestFloor.At(map, 1));
            foreach (var uid in new[] { oni, second })
            {
                if (!entMan.TryGetComponent<WGOniRingFighterComponent>(uid, out var rules))
                    continue;

                rules.DrawTime = TimeSpan.FromSeconds(0.2);
                rules.BowTime = TimeSpan.FromSeconds(0.3);
            }
        });
        await pair.RunTicksSync(5);
        return (map, oni, second);
    }

    /// <summary>Has the first call the second into a ring, and runs to the bell.</summary>
    private static async Task Fight(TestPair pair, EntityUid one, EntityUid two)
    {
        var server = pair.Server;
        await server.WaitAssertion(() => Assert.That(server.System<WGOniRingSystem>().TryCall(one, two, WGOniForfeit.Carry), Is.True));
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => Assert.That(server.System<WGPlayerAskSystem>().TryAccept(two, CarryOffer), Is.True));
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<WGOniBoutComponent>(two).Live, Is.True, "no bell"));
    }

    private static void Punch(IEntityManager entMan, EntityUid user, EntityUid target)
    {
        entMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
        Assert.That(entMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(user, user, entMan.GetComponent<MeleeWeaponComponent>(user), target), Is.True, "no swing was made");
    }

    private static float Hurt(IEntityManager entMan, EntityUid uid)
    {
        var total = entMan.GetComponent<DamageableComponent>(uid).TotalDamage;
        return total.Float();
    }
}
