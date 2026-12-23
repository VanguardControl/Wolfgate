#nullable enable
using System.Numerics;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceTajaran;
using Content.Shared._WG.ExtraInteractions;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>Only a cup taken from the host's hand and drunk makes a guest, one every five minutes, and only a host can tell.</summary>
[TestFixture]
[TestOf(typeof(WGGuestTeaSystem))]
public sealed class GuestTeaTest
{
    private const string Tea = "WGTeaCaravan";
    private const string HostName = "Rrakir Zahirra";

    [TestCase("Milk", "TableSalt", 30f)]
    [TestCase("TableSalt", "Milk", 30f)]
    [TestCase("Milk", "TableSalt", 37.5f)] // a stirred kettle
    [TestCase("TableSalt", "Milk", 37.5f)]
    public async Task OneBundleMakesFourCups(string first, string second, float brew)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        await server.WaitAssertion(() =>
        {
            // The kettle after the herbs have steeped, then milk and salt in either order.
            var kettle = entMan.SpawnAttachedTo("WGCookKettle", map.GridCoords);
            Assert.That(solutions.TryGetSolution(kettle, "pot", out var soln, out var pot), Is.True);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(55));
            solutions.TryAddReagent(soln.Value, "WGTeaCaravanStrong", FixedPoint2.New(brew));
            Pour(first);
            Assert.That(pot!.GetTotalPrototypeQuantity(Tea), Is.EqualTo(FixedPoint2.Zero));
            Pour(second);
            Assert.That(pot.GetTotalPrototypeQuantity(Tea).Float(), Is.EqualTo(112f).Within(0.5f));

            void Pour(string reagent)
            {
                var amount = FixedPoint2.New(reagent == "Milk" ? 25 : 2);
                solutions.TryAddReagent(soln!.Value, reagent, amount, out var taken);
                Assert.That(taken, Is.EqualTo(amount), $"no room in the kettle for the {reagent}");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACupFromTheHandMakesAGuest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var offers = entMan.System<WGItemOfferSystem>();
        var tea = entMan.System<WGGuestTeaSystem>();
        var examine = entMan.System<ExamineSystemShared>();
        var inventory = entMan.System<InventorySystem>();

        EntityUid host = default, other = default, guest = default, second = default;
        await server.WaitPost(() =>
        {
            host = Spawn("MobTajaran", 0f);
            other = Spawn("MobTajaran", 0.3f);
            guest = Spawn("MobHuman", 0.5f);
            second = Spawn("MobHuman", 0.7f);
            entMan.System<MetaDataSystem>().SetEntityName(host, HostName);
            server.PlayerMan.SetAttachedEntity(pair.Player!, host);

            EntityUid Spawn(string id, float x)
            {
                var uid = entMan.SpawnAttachedTo(id, map.GridCoords.Offset(new Vector2(x, 0.5f)));
                TajaranTestKit.Protect(entMan, uid);
                return uid;
            }
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            // Picked up off the floor, the tea is only tea.
            var loose = Cup();
            Assert.That(hands.TryPickupAnyHand(guest, loose), Is.True);
            Drink(guest, loose);
            Assert.That(tea.IsGuestOf(guest, host), Is.False, "a cup nobody poured made a guest");
            entMan.DeleteEntity(loose);

            var cup = Hand(host, guest);
            Assert.That(tea.IsGuestOf(guest, host), Is.False, "a guest before the first sip");
            var early = Hand(host, second);
            Drink(guest, cup);
            Assert.Multiple(() =>
            {
                Assert.That(tea.IsGuestOf(guest, host), Is.True);
                Assert.That(entMan.GetComponent<WGComfortComponent>(host).Comfort, Is.EqualTo(10f).Within(0.01f));
                Assert.That(entMan.GetComponent<WGComfortComponent>(guest).Comfort, Is.EqualTo(10f).Within(0.01f));
            });

            // The next guest has to wait, even one who was handed a cup before and a host who has left the body since. More of
            // the same cup adds nothing.
            Drink(guest, cup);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            Drink(second, early);
            Drink(second, Hand(host, second));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WGComfortComponent>(host).Comfort, Is.EqualTo(10f).Within(0.01f));
                Assert.That(tea.IsGuestOf(second, host), Is.False, "a second guest inside five minutes");
            });

            Assert.Multiple(() =>
            {
                Assert.That(Look(other, guest), Does.Contain(HostName));
                Assert.That(Look(second, guest), Does.Not.Contain(HostName), "a human can tell a guest");
            });
            var mask = entMan.SpawnAttachedTo("ClothingMaskGasSyndicate", map.GridCoords);
            Assert.That(inventory.TryEquip(guest, mask, "mask", silent: true, force: true), Is.True);
            Assert.That(Look(other, guest), Does.Not.Contain(HostName), "a covered face gives the guest away");

            EntityUid Cup()
            {
                var made = entMan.SpawnAttachedTo("WGCookCup", map.GridCoords);
                Assert.That(solutions.TryGetSolution(made, "drink", out var soln), Is.True);
                solutions.TryAddReagent(soln!.Value, Tea, FixedPoint2.New(30));
                return made;
            }

            EntityUid Hand(EntityUid from, EntityUid to)
            {
                var poured = Cup();
                Assert.That(hands.TryPickup(from, poured), Is.True);
                Assert.That(offers.TryOffer(from), Is.True);
                Assert.That(offers.TryTake((from, entMan.GetComponent<WGItemOfferComponent>(from)), to), Is.True);
                return poured;
            }

            void Drink(EntityUid drinker, EntityUid from)
            {
                var ev = new WGDrankEvent(from, new Solution(Tea, FixedPoint2.New(5)));
                entMan.EventBus.RaiseLocalEvent(drinker, ref ev);
            }

            string Look(EntityUid viewer, EntityUid at) => examine.GetExamineText(at, viewer).ToString();
        });

        await pair.CleanReturnAsync();
    }
}