#nullable enable
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceThaven.StillTouch;
using Content.Shared._Onyx.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>The still touch needs a yes, bare hands and peace, costs the Thaven, and never adds to a painkiller.</summary>
[TestFixture]
[TestOf(typeof(WGStillTouchSystem))]
public sealed class StillTouchTest
{
    private const string Alert = "WGThavenStillTouchOffer";
    private const string Healer = "WGThavenTestHealer";
    private const string Key = "WGStillTouch";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobThaven
  id: WGThavenTestHealer
  components:
  - type: WGStillTouch
    holdTime: 1
";

    [Test]
    public async Task CalmsOnceAndCostsStamina()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var touch = server.System<WGStillTouchSystem>();
        var ask = server.System<WGPlayerAskSystem>();
        var stamina = server.System<StaminaSystem>();

        EntityUid thaven = default, patient = default;
        await server.WaitAssertion(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Healer, 1, 1);
            patient = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 2, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player!, patient);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(touch.TryOffer(Body(entMan, thaven), patient), Is.True);
            Assert.That(entMan.HasComponent<WGStillTouchedComponent>(patient), Is.False, "calmed without asking");
            Assert.That(ask.TryAccept(patient, Alert), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGStillTouchedComponent>(patient), Is.True);
            Assert.That(entMan.GetComponent<PainComponent>(patient).Suppression.Float(), Is.InRange(40f, 60f));
            Assert.That(stamina.GetStaminaDamage(thaven), Is.InRange(25f, 30f));
            Assert.That(touch.TryOffer(Body(entMan, thaven), patient), Is.False, "calmed again at once");

            var other = ThavenTestKit.Place(entMan, map, Healer, 2, 2);
            Assert.That(touch.TryOffer(Body(entMan, other), patient), Is.False, "another Thaven is a way round the wait");
            Assert.That(server.System<PainSystem>().SuppressPain(patient, "Painkiller", 60, TimeSpan.FromMinutes(5)), Is.True);
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            var pain = entMan.GetComponent<PainComponent>(patient);
            Assert.That(pain.SuppressionModifiers.ContainsKey(Key), Is.False, "it adds to a painkiller");
            Assert.That(pain.Suppression.Float(), Is.InRange(50f, 60f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsBareHandsAndPeace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var touch = server.System<WGStillTouchSystem>();
        var ask = server.System<WGPlayerAskSystem>();
        var combat = server.System<SharedCombatModeSystem>();
        var hands = server.System<SharedHandsSystem>();
        var inventory = server.System<InventorySystem>();

        EntityUid thaven = default, patient = default;
        await server.WaitPost(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Healer, 1, 1);
            patient = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 2, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player!, patient);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var far = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 6, 1);
            var body = Body(entMan, thaven);
            Assert.That(touch.TryOffer(body, far), Is.False, "from across the room");

            foreach (var fighter in new[] { thaven, patient })
            {
                combat.SetInCombatMode(fighter, true);
                Assert.That(touch.TryOffer(body, patient), Is.False, "in combat mode");
                combat.SetInCombatMode(fighter, false);
            }

            var rock = ThavenTestKit.Place(entMan, map, ThavenTestKit.Rock, 1, 1);
            Assert.That(hands.TryPickupAnyHand(thaven, rock), Is.True);
            Assert.That(touch.TryOffer(body, patient), Is.False, "with a rock in hand");
            Assert.That(hands.TryDrop(thaven, rock, checkActionBlocker: false), Is.True);

            var gloves = ThavenTestKit.Place(entMan, map, "ClothingHandsGlovesColorBlack", 1, 1);
            Assert.That(inventory.TryEquip(thaven, gloves, "gloves", force: true), Is.True);
            Assert.That(touch.TryOffer(body, patient), Is.False, "through gloves");
            entMan.DeleteEntity(gloves);

            Assert.That(touch.TryOffer(body, patient), Is.True);
            Assert.That(ask.TryAccept(patient, Alert), Is.True);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(thaven), Is.True, "Precondition: the Thaven isn't holding anyone.");
            combat.SetInCombatMode(patient, true);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGStillTouchedComponent>(patient), Is.False, "a patient ready to fight is calmed");
            Assert.That(server.System<StaminaSystem>().GetStaminaDamage(thaven), Is.Zero, "it costs stamina for nothing");

            // The same two at peace, so only the combat mode stopped it. The first question has been answered.
            combat.SetInCombatMode(patient, false);
            Assert.That(touch.TryOffer(Body(entMan, thaven), patient), Is.True);
            Assert.That(ask.TryAccept(patient, Alert), Is.True);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGStillTouchedComponent>(patient), Is.True));

        await pair.CleanReturnAsync();
    }

    private static Entity<WGStillTouchComponent> Body(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGStillTouchComponent>(uid));
    }
}
