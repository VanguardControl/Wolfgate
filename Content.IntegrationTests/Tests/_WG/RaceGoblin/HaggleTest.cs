#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceGoblin;
using Content.Server._WG.RaceGoblin.Haggle;
using Content.Server._WG.ShipCommand;
using Content.Server._WG.Traders;
using Content.Shared._WG.ShipCommand;
using Content.Shared._WG.Traders;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>A haggled price goes for one purchase of goods, is capped, and is remembered for the player.</summary>
[TestFixture]
[TestOf(typeof(WGHaggleSystem))]
public sealed class HaggleTest
{
    private const string Trader = "WGTraderTools";
    private const string Goods = "Wrench";
    private const string Weapon = "WeaponPistolMk58";

    [Test]
    public async Task HagglesForOnePurchase()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var haggle = server.System<WGHaggleSystem>();
        var services = server.System<WGShipServiceSystem>();
        var traders = server.System<TraderSystem>();
        var shops = server.System<TraderShopSystem>();

        EntityUid trader = default, goblin = default, human = default;
        await server.WaitAssertion(() =>
        {
            GoblinTestKit.Place(entMan, map, "Table", 3, 1);
            trader = GoblinTestKit.Place(entMan, map, Trader, 3, 2);
            goblin = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 2, 1);
            human = GoblinTestKit.PlaceBody(entMan, map, "MobHuman", 4, 1);
            traders.RefreshTable((trader, entMan.GetComponent<TraderComponent>(trader)));

            Assert.That(haggle.TryStart(trader, human), Is.False, "a human haggles");
            Assert.That(Price(goblin, 1000), Is.EqualTo(1000));

            Assert.That(haggle.TryStart(trader, goblin), Is.True);
            Say("ten");
            Assert.That(Shop().Records, Is.Empty, "a slip of the tongue used up the try");

            traders.EndConversation((trader, entMan.GetComponent<TraderComponent>(trader)));
            Assert.That(haggle.TryStart(trader, goblin), Is.True);
            Say("50%");
            Assert.That(Shop().Round!.Asked, Is.EqualTo(WGHaggleSystem.MostPercent));

            // Settling for the first offer.
            Answer(false);
            Assert.That(Shop().Round, Is.Null);
            Assert.That(Record().Percent, Is.EqualTo(4));

            // Closing the window changes nothing, and neither does coming back.
            traders.EndConversation((trader, entMan.GetComponent<TraderComponent>(trader)));
            Assert.That(haggle.TryStart(trader, goblin), Is.False, "a second try right away");
            Assert.That(Price(goblin, 1000), Is.EqualTo(960));
            Assert.That(Price(goblin, 1000000), Is.EqualTo(999000), "more than 1,000 off");
            Assert.That(Price(human, 1000), Is.EqualTo(1000));
            Assert.That(services.Quote(trader, goblin, WGShipServiceKind.Counter, 1000), Is.EqualTo(1000), "a service got cheaper");
            Assert.That(services.Quote(trader, goblin, WGShipServiceKind.Vending, 1000, out _, new[] { Goods }), Is.EqualTo(1000));
            Assert.That(services.Quote(trader, goblin, WGShipServiceKind.Counter, 1000, out _, new[] { Goods, Weapon }), Is.EqualTo(1000),
                "a weapon got cheaper");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var shop = (trader, entMan.GetComponent<TraderShopComponent>(trader));
            var counter = (trader, entMan.GetComponent<TraderComponent>(trader));
            var line = shops.GetStock(shop).First(entry => entry.Item == Goods);
            var basket = new Dictionary<string, int> { [Goods] = 20 };
            var full = line.Price * 20;
            var cash = GoblinTestKit.Place(entMan, map, "SpaceCash", 3, 1);
            server.System<SharedStackSystem>().SetCount(cash, full * 3);

            var before = Wrenches();
            Assert.That(shops.TryCheckout(shop, counter, goblin, basket), Is.True);
            Assert.That(Record().Percent, Is.Zero, "the deal outlived a purchase");
            Assert.That(Wrenches().Except(before).All(good => entMan.HasComponent<WGBargainComponent>(good)), Is.True, "the goods resell at full price");
            Assert.That(Price(goblin, 1000), Is.EqualTo(1000));

            // An annoyed shopkeeper.
            Record().AnnoyedUntil = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(1);
            Assert.That(Price(goblin, 1000), Is.EqualTo(1100));
            Assert.That(Price(human, 1000), Is.EqualTo(1000));
        });

        await pair.CleanReturnAsync();

        int Price(EntityUid who, int price)
        {
            return services.Quote(trader, who, WGShipServiceKind.Counter, price, out _, new[] { Goods });
        }

        void Say(string text)
        {
            var ev = new TraderTextEnteredEvent(trader, goblin, text);
            entMan.EventBus.RaiseLocalEvent(trader, ref ev);
        }

        void Answer(bool push)
        {
            var ev = new TraderConfirmedEvent(trader, goblin, push);
            entMan.EventBus.RaiseLocalEvent(trader, ref ev);
        }

        WGHaggleShopComponent Shop()
        {
            return entMan.GetComponent<WGHaggleShopComponent>(trader);
        }

        WGHaggleRecord Record()
        {
            return Shop().Records[server.System<WGGoblinBodySystem>().PlayerKey(goblin)];
        }

        HashSet<EntityUid> Wrenches()
        {
            var found = new HashSet<EntityUid>();
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == Goods)
                    found.Add(uid);
            }

            return found;
        }
    }

    [Test]
    public void OffersClimbToWhatWasAsked()
    {
        for (var asked = 1; asked <= WGHaggleSystem.MostPercent; asked++)
        {
            var last = 0;
            for (var number = 1; number <= WGHaggleSystem.LastOffer; number++)
            {
                var offer = WGHaggleSystem.Offer(asked, number);
                Assert.That(offer, Is.GreaterThanOrEqualTo(Math.Max(1, last)).And.LessThanOrEqualTo(asked));
                last = offer;
            }

            Assert.That(last, Is.EqualTo(asked));
            Assert.That(WGHaggleSystem.Risk(asked, 2), Is.GreaterThan(WGHaggleSystem.Risk(asked, 1)).And.LessThanOrEqualTo(0.5f));
        }

        Assert.That(WGHaggleSystem.Offer(10, 1), Is.EqualTo(4));
        Assert.That(WGHaggleSystem.Offer(10, 2), Is.EqualTo(7));
    }

    [Test]
    public async Task BarredGoodsAreRealComponents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.ResolveDependency<IComponentFactory>();
            Assert.That(server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(GoblinTestKit.Goblin)
                .TryComp<WGHagglerComponent>(out var haggler, factory), Is.True);
            foreach (var name in haggler!.Barred)
            {
                Assert.That(factory.TryGetRegistration(name, out _), Is.True, $"{name} is no component");
            }
        });

        await pair.CleanReturnAsync();
    }
}
