#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._NF.Bank;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server._WG.Traders;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Shipyard;
using Content.Shared._WG.Traders;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>
/// One person can own several ships: the ID keeps the first deed and each further ship comes with a deed card, which
/// opens, flies and sells its own ship only and is nobody's ID. A refused purchase makes no card.
/// </summary>
[TestFixture]
[TestOf(typeof(WGShipDeedCardComponent))]
public sealed class MoreShipsTest
{
    private const string VesselProto = "Guppy";
    private const string IdProto = "PassengerIDCard";
    private const string HumanProto = "MobHuman";
    private const string SalesmanProto = "WGTraderUsedShips";
    private const string VoucherProto = "ShipVoucherFrontierService";
    private const string VoucherVessel = "Spessbite";
    private const string LotShip = "Second Hand";

    [Test]
    public async Task ThreeShipsOnOneId()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var access = entMan.System<WGShipAccessSystem>();
        var locks = entMan.System<ShuttleConsoleLockSystem>();
        var (console, customer, idCard) = await OpenShipyard(pair, 3);

        EntityUid first = default;
        List<EntityUid> cards = new();
        await server.WaitAssertion(() =>
        {
            Buy(entMan, console, customer);
            first = ShipOf(entMan, idCard);
            Assert.That(DeedCards(entMan), Is.Empty, "The first ship's deed goes on the ID.");

            Buy(entMan, console, customer);
            Assert.That(DeedCards(entMan), Has.Count.EqualTo(1), $"The second ship comes with one deed card; the console said: {LastPopup(entMan)}");
            Buy(entMan, console, customer);

            cards = DeedCards(entMan);
            Assert.That(cards, Has.Count.EqualTo(2), $"The third ship comes with one more; the console said: {LastPopup(entMan)}");
            Assert.That(ShipOf(entMan, idCard), Is.EqualTo(first), "The ID keeps the first ship.");
            Assert.That(cards.Select(card => ShipOf(entMan, card)).Append(first).Distinct().Count(), Is.EqualTo(3), "Each card holds a ship of its own.");
            var shipyard = entMan.System<ShipyardSystem>();
            Assert.That(shipyard.ShownShip(console, idCard).Name, Is.EqualTo(shipyard.GetDeedName(idCard)), "The console goes on showing the ship on the ID.");
            Assert.That(shipyard.ShownShip(console, idCard).Value, Is.GreaterThan(0), "The ship on the ID can still be sold.");

            foreach (var card in cards)
            {
                var ship = ShipOf(entMan, card);
                Assert.That(hands.IsHolding(customer, card), "The card is handed to the buyer.");
                Assert.That(entMan.GetComponent<MetaDataComponent>(card).EntityName, Does.Contain(entMan.GetComponent<MetaDataComponent>(ship).EntityName),
                    "The card is named after its ship.");
                Assert.That(entMan.GetComponent<AccessComponent>(card).Tags, Is.Empty, "A deed card carries no access.");
                Assert.That(entMan.GetComponent<ShipOwnershipComponent>(ship).OwnerUserId, Is.EqualTo(pair.Client.Session!.UserId));
                Assert.That(entMan.System<IdCardOwnerSystem>().IsOwnedBy(card, customer), "The card is stamped to the buyer, so a trader takes it.");
            }

            Assert.That(entMan.System<SharedIdCardSystem>().TryFindIdCard(customer, out _), Is.False, "A deed card in hand is not taken for an ID.");
        });

        // The doors are keyed to each card by a check that runs every two seconds.
        bool Keyed(EntityUid card)
        {
            return access.TryGetKey(card, out var key)
                   && entMan.GetComponent<WGShipAccessComponent>(ShipOf(entMan, card)).OwnerKeys.Contains(key);
        }

        for (var tick = 0; tick < 600 && !cards.Append(idCard).All(Keyed); tick++)
            await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            var ships = cards.Append(idCard).ToDictionary(card => card, card => ShipOf(entMan, card));
            foreach (var card in ships.Keys)
            {
                Assert.That(access.TryGetKey(card, out var key), $"{entMan.ToPrettyString(card)} has no crew record to key a door to.");
                foreach (var (other, ship) in ships)
                {
                    var own = other == card;
                    Assert.That(entMan.GetComponent<WGShipAccessComponent>(ship).OwnerKeys.Contains(key), Is.EqualTo(own),
                        $"{entMan.ToPrettyString(card)} on the doors of {entMan.ToPrettyString(ship)}.");

                    var (helm, helmLock) = Helm(entMan, ship);
                    Assert.That(locks.GetEffectiveLockState(helm, helmLock), "Precondition: a bought ship's helm is locked.");
                    Assert.That(locks.TryUnlock(helm, card, helmLock), Is.EqualTo(own), $"{entMan.ToPrettyString(card)} at the helm of {entMan.ToPrettyString(ship)}.");
                    if (own)
                        locks.SetShuttleId(helm, ship.ToString(), helmLock);
                }
            }

            // Lent to someone else, a deed card makes them the owner of its ship alone. The buyer keeps it by registration.
            var card2 = cards[0];
            var card3 = cards[1];
            Assert.That(hands.TryDrop(customer, card2, checkActionBlocker: false) && hands.TryDrop(customer, card3, checkActionBlocker: false));
            var friend = entMan.SpawnAttachedTo(HumanProto, entMan.GetComponent<TransformComponent>(customer).Coordinates);
            Assert.That(hands.TryPickupAnyHand(friend, card2, checkActionBlocker: false));
            Assert.That(access.IsOwner(friend, ships[card2]), "A borrower flies the ship whose card they hold.");
            Assert.That(access.IsOwner(friend, ships[card3]), Is.False);
            Assert.That(access.IsOwner(friend, first), Is.False);
            Assert.That(access.IsOwner(customer, ships[card2]) && access.IsOwner(customer, ships[card3]), "The buyer owns a further ship without its card.");

            // A deed card in the slot buys nothing.
            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _));
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, card3, null), "A shipyard console takes a deed card.");
            Buy(entMan, console, customer);
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("wg-ship-deed-card-no-id")));
            Assert.That(DeedCards(entMan), Has.Count.EqualTo(2));

            // An order given while another card was in the slot is refused.
            var stale = new ShipyardConsoleRenameMessage("First Wind")
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Shipyard,
                WGShip = entMan.GetNetEntity(first),
            };
            entMan.EventBus.RaiseLocalEvent(console, stale);
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("wg-ship-deed-card-swapped")));
            Assert.That(entMan.GetComponent<ShuttleDeedComponent>(card3).ShuttleName, Is.Not.EqualTo("First Wind"));
            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleSellMessage
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Shipyard,
                WGShip = entMan.GetNetEntity(first),
            });
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("wg-ship-deed-card-swapped")), "A sale confirmed for the first ship went on with the third.");
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card3));

            // Renaming with the card renames the card.
            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleRenameMessage("Third Wind")
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Shipyard,
                WGShip = entMan.GetNetEntity(ships[card3]),
            });
            Assert.That(entMan.GetComponent<ShuttleDeedComponent>(card3).ShuttleName, Is.EqualTo("Third Wind"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(card3).EntityName, Does.Contain("Third Wind"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Selling the second ship uses up its card and leaves the first ship and its deed alone. A copy of the sold ship's deed
    /// sells nothing. The shift-end panel sells the ship wherever it is, so the test needs no docks.
    /// </summary>
    [Test]
    public async Task SellingTheSecondLeavesTheFirst()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();
        var (console, customer, idCard) = await OpenShipyard(pair, 2);

        EntityUid first = default, second = default, card = default;
        await server.WaitAssertion(() =>
        {
            // The panel sells to the station that hosts the sector's services.
            var station = entMan.System<StationSystem>().GetOwningStation(console)!.Value;
#pragma warning disable RA0002
            var host = entMan.GetComponent<StationSectorServiceHostComponent>(station);
            if (!host.SectorUid.Valid)
                host.SectorUid = entMan.Spawn();
#pragma warning restore RA0002

            Buy(entMan, console, customer);
            Buy(entMan, console, customer);
            card = DeedCards(entMan).Single();
            first = ShipOf(entMan, idCard);
            second = ShipOf(entMan, card);
        });

        // A ship still on its way in can't be sold.
        await PoolManager.WaitUntil(server, () => !entMan.HasComponent<FTLComponent>(second), maxTicks: 3000);

        await server.WaitAssertion(() =>
        {
            var copy = entMan.SpawnAttachedTo(IdProto, entMan.GetComponent<TransformComponent>(customer).Coordinates);
            Assert.That(shipyard.GrantDeed(second, copy, "Copy"));

            // The ID is in the console, so the card in the customer's hand is the only deed on them.
            var before = entMan.GetComponent<BankAccountComponent>(customer).Balance;
            Assert.That(shipyard.TryShiftEndQuote(customer, out var quoted, out _, out _) && quoted == second, "The panel offers the ship on the card.");
            Assert.That(shipyard.TryShiftEndSell(customer, first, out var refusal), Is.False, "A sale quoted for the first ship sold the second.");
            Assert.That(refusal, Is.EqualTo(Loc.GetString("wg-shift-end-ship-changed")));
            Assert.That(shipyard.TryGetDeedShip(card, out _) && entMan.GetComponent<BankAccountComponent>(customer).Balance == before);
            Assert.That(shipyard.TryShiftEndSell(customer, second, out refusal), refusal);
            var paid = entMan.GetComponent<BankAccountComponent>(customer).Balance;
            Assert.That(paid, Is.GreaterThan(before), "The sale paid nothing.");

            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), Is.False, "The sold ship's deed is off its card.");
            Assert.That(ShipOf(entMan, idCard), Is.EqualTo(first), "The ID keeps the first ship.");
            Assert.That(shipyard.TryGetDeedShip(idCard, out _), "The first ship is still there.");

            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _));
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, copy, null));
            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleSellMessage { Actor = customer, UiKey = ShipyardConsoleUiKey.Shipyard });
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("shipyard-console-sale-invalid-ship")), "A copy of the deed sold the ship again.");
            Assert.That(entMan.GetComponent<BankAccountComponent>(customer).Balance, Is.EqualTo(paid), "The ship was paid for twice.");
        });

        // Deletions are queued, so look a tick later.
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(card), "A card whose ship is sold is used up."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusedPurchaseMakesNoCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (console, customer, idCard) = await OpenShipyard(pair, 2);

        await server.WaitAssertion(() =>
        {
            Buy(entMan, console, customer);
            var first = ShipOf(entMan, idCard);

            // An Ironman's account is frozen, so the hull is loaded and then the payment is refused.
            entMan.EnsureComponent<IronmanComponent>(customer);
            Buy(entMan, console, customer);
            var price = server.ProtoMan.Index<VesselPrototype>(VesselProto).Price;
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("cargo-console-insufficient-funds", ("cost", price))));
            Assert.That(DeedCards(entMan), Is.Empty, "A refused purchase made a deed card.");
            Assert.That(ShipOf(entMan, idCard), Is.EqualTo(first));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A voucher is good for one ship at a time, and an ID's further ships don't change that.</summary>
    [Test]
    public async Task VoucherStaysGoodForOneShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (console, customer, _) = await OpenShipyard(pair, 1);

        await server.WaitAssertion(() =>
        {
            var slots = entMan.System<ItemSlotsSystem>();
            var voucher = entMan.SpawnAttachedTo(VoucherProto, entMan.GetComponent<TransformComponent>(customer).Coordinates);
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _));
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, voucher, null));

            Buy(entMan, console, customer, VoucherVessel);
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(voucher), $"The voucher purchase should go through; the console said: {LastPopup(entMan)}");
            var ship = ShipOf(entMan, voucher);

            Buy(entMan, console, customer, VoucherVessel);
            Assert.That(LastPopup(entMan), Is.EqualTo(Loc.GetString("wg-ship-deed-card-one-ship")));
            Assert.That(ShipOf(entMan, voucher), Is.EqualTo(ship));
            Assert.That(DeedCards(entMan), Is.Empty, "A voucher made a deed card.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The used ship salesman sells a second ship: its deed card lands on his counter, he still knows the customer by their
    /// ID and he takes the card to buy that ship back.
    /// </summary>
    [Test]
    public async Task SalesmanSellsASecondShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var traders = entMan.System<TraderSystem>();
        var shipyard = entMan.System<ShipyardSystem>();
        var market = entMan.System<UsedShipMarketSystem>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var gridUid = map.Grid.Owner;
        var counter = new EntityCoordinates(gridUid, 0.5f, -0.5f);

        EntityUid salesman = default, customer = default, idCard = default, first = default, sold = default;
        UsedShipListing? listing = null;
        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.SetTile(gridUid, map.Grid.Comp, new Vector2i(0, -1), map.Tile.Tile);
            maps.SetTile(gridUid, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);

            var station = entMan.Spawn();
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationRecordsComponent>(station);
            entMan.EnsureComponent<StationSectorServiceHostComponent>(station);
            entMan.System<StationSystem>().AddGridToStation(station, gridUid);

            salesman = entMan.SpawnAttachedTo(SalesmanProto, new EntityCoordinates(gridUid, 0.5f, 0.5f));
            entMan.SpawnAttachedTo("Table", counter);

            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(session.ContentData()?.Mind);
            customer = entMan.SpawnAttachedTo(HumanProto, new EntityCoordinates(gridUid, 1.5f, 0.5f));
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, customer);

            var vessel = server.ProtoMan.Index<VesselPrototype>(VesselProto);
            var loader = entMan.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, vessel.ShuttlePath, out var owned, offset: new Vector2(60, 0)));
            Assert.That(loader.TryLoadGrid(map.MapId, vessel.ShuttlePath, out var traded, offset: new Vector2(120, 0)));
            first = owned!.Value.Owner;
            sold = traded!.Value.Owner;
            entMan.System<MetaDataSystem>().SetEntityName(sold, LotShip);
            entMan.EnsureComponent<VesselComponent>(sold).VesselId = VesselProto;

            idCard = entMan.SpawnAttachedTo(IdProto, counter);
            entMan.EnsureComponent<IdCardOwnerComponent>(idCard).UserId = session.UserId;
            Assert.That(shipyard.TryAssignDeed(first, idCard, session, vessel));

            var console = entMan.SpawnAttachedTo("ComputerShipyard", new EntityCoordinates(gridUid, 1.5f, 0.5f));
            Assert.That(market.TryCapture(sold, console, shipyard.GetShipAppraisal(sold), UsedShipMarketSystem.DefaultMarkup,
                UsedShipMarketSystem.DefaultRelistDelay, out listing));
            entMan.DeleteEntity(console);
        });

        // The copy takes many ticks.
        for (var i = 0; i < 1800 && !(listing!.Ready && entMan.Deleted(sold)); i++)
            await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(listing!.Ready, "The copy should have finished.");
            listing.AvailableAt = listing.SoldAt;
            Fund(entMan, customer, listing.Price);

            var trader = new Entity<TraderComponent>(salesman, entMan.GetComponent<TraderComponent>(salesman));
            traders.RefreshTable(trader);
            Assert.That(traders.TryStartConversation(trader, customer), "The salesman should have started talking.");
            entMan.EventBus.RaiseLocalEvent(salesman, new TraderUsedShipBuyMessage(listing.Id)
            {
                Actor = customer,
                UiKey = TraderUiKey.UsedShips,
            });

            Assert.That(market.Listings, Does.Not.Contain(listing), $"The ship wasn't sold; the salesman said: {trader.Comp.CurrentLine}");
            var card = DeedCards(entMan).Single();
            Assert.That(ShipOf(entMan, idCard), Is.EqualTo(first), "The ID keeps the first ship.");
            Assert.That(ShipOf(entMan, card), Is.Not.EqualTo(first));
            Assert.That(traders.GetZoneItems(trader), Does.Contain(card), "The deed card should be on the counter.");
            Assert.That(trader.Comp.CurrentLine, Is.EqualTo(Loc.GetString("trader-used-sold-deed-card", ("ship", LotShip))));

            Assert.That(traders.TryGetZoneId(trader, customer, out var id, out _) && id == idCard, "The salesman took the deed card for an ID.");
            Assert.That(traders.TryGetZoneDeed(trader, customer, out var deed, out _) && deed == card, "The deed card goes before the ID for its ship.");

            // With the deed card alone he knows no ID, but still finds the ship.
            entMan.DeleteEntity(idCard);
            Assert.That(traders.TryGetZoneId(trader, customer, out _, out _), Is.False);
            Assert.That(traders.TryGetZoneDeed(trader, customer, out deed, out _) && deed == card);

            traders.EndConversation(trader, farewell: false);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship staff hand out that has no station still gets a deed card with a crew record, so its doors can be keyed to it.
    /// </summary>
    [Test]
    public async Task ADeedCardForAHullWithNoStationOpensIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (console, customer, idCard) = await OpenShipyard(pair, 1);

        await server.WaitAssertion(() =>
        {
            Buy(entMan, console, customer);
            var first = ShipOf(entMan, idCard);

            var maps = entMan.System<SharedMapSystem>();
            var hull = maps.CreateGridEntity(entMan.GetComponent<TransformComponent>(customer).MapID);
            maps.SetTile(hull.Owner, hull.Comp, Vector2i.Zero, new Tile(1));
            entMan.System<SharedTransformSystem>().SetWorldPosition(hull.Owner, new Vector2(400f, 0f));
            entMan.EnsureComponent<ShuttleComponent>(hull.Owner);
            Assert.That(entMan.System<StationSystem>().GetOwningStation(hull.Owner), Is.Null, "Precondition: the hull has no station.");

            // The sector's records hold what no station does.
            var sector = entMan.System<SectorServiceSystem>().GetServiceEntity();
            Assert.That(entMan.HasComponent<StationRecordsComponent>(sector), "Precondition: the sector keeps crew records.");

            var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
            var card = entMan.System<ShipyardSystem>().GrantDeedOrCard(hull.Owner, idCard, "Owner", customer, session);
            Assert.That(card, Is.Not.Null.And.Not.EqualTo(idCard), "The ID is taken, so the deed comes on a card of its own.");
            Assert.That(ShipOf(entMan, idCard), Is.EqualTo(first));

            var access = entMan.System<WGShipAccessSystem>();
            Assert.That(access.TryGetKey(card!.Value, out var key), "A deed card with no crew record opens no door.");
            Assert.That(access.TryGetKey(idCard, out var own) && own != key, "The card shares no key with its owner's ID.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A console with an ID in its slot and a customer with money for this many ships.</summary>
    private static async Task<(EntityUid Console, EntityUid Customer, EntityUid IdCard)> OpenShipyard(TestPair pair, int ships)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        (EntityUid Console, EntityUid Customer, EntityUid IdCard) scene = default;
        await server.WaitPost(() => scene = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session));
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            Fund(entMan, scene.Customer, server.ProtoMan.Index<VesselPrototype>(VesselProto).Price * ships);
            IronmanShipPurchaseTest.OpenListing(entMan, scene.Console, scene.Customer);
        });
        return scene;
    }

    private static void Fund(IEntityManager entMan, EntityUid customer, int amount)
    {
        var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
        if (bank.Balance < amount)
            Assert.That(entMan.System<BankSystem>().TryBankDeposit(customer, amount, tax: false), "Could not fund the account.");
    }

    private static void Buy(IEntityManager entMan, EntityUid console, EntityUid customer, string vessel = VesselProto)
    {
        entMan.System<ShipyardSystem>().LastConsolePopup = null;
        entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(vessel)
        {
            Actor = customer,
            UiKey = ShipyardConsoleUiKey.Shipyard,
        });
    }

    private static string? LastPopup(IEntityManager entMan)
    {
        return entMan.System<ShipyardSystem>().LastConsolePopup;
    }

    private static EntityUid ShipOf(IEntityManager entMan, EntityUid card)
    {
        Assert.That(entMan.TryGetComponent<ShuttleDeedComponent>(card, out var deed) && deed.ShuttleUid != null,
            $"{entMan.ToPrettyString(card)} holds no deed; the console said: {LastPopup(entMan)}");
        return deed!.ShuttleUid!.Value;
    }

    private static List<EntityUid> DeedCards(IEntityManager entMan)
    {
        var cards = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<WGShipDeedCardComponent>();
        while (query.MoveNext(out var uid, out _))
            cards.Add(uid);

        return cards;
    }

    private static (EntityUid Helm, ShuttleConsoleLockComponent Lock) Helm(IEntityManager entMan, EntityUid ship)
    {
        var query = entMan.AllEntityQueryEnumerator<ShuttleConsoleLockComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.GridUid == ship)
                return (uid, comp);
        }

        Assert.Fail($"{entMan.ToPrettyString(ship)} has no helm.");
        return default;
    }
}
