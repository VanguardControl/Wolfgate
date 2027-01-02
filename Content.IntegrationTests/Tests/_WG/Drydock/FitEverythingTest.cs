#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Drydock;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Power.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>
/// One drydock job fits every picked refit line for what the lines cost one after another, inside its time limit, and
/// refunds what it didn't get to.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class FitEverythingTest
{
    private static readonly string[] Plating = { "WGRefitReinforced", "WGRefitPlastitanium", "WGRefitDurasteel" };

    /// <summary>Every line on a mixed hull costs the same in one job as bought in order, and all of it is fitted and owned.</summary>
    [Test]
    public async Task CostsAndFitsWhatTheLinesDoOneByOne()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var refits = server.System<WGShipRefitSystem>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        EntityUid station = default, console = default, ship = default, twin = default, payer = default;
        await server.WaitAssertion(() =>
        {
            (station, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            ship = DrydockTest.CreateShip(pair, map.MapId);
            twin = DrydockTest.CreateShip(pair, map.MapId, new Vector2(-400, -400));
            BuildMixedHull(pair, ship);
            BuildMixedHull(pair, twin);
            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await server.WaitRunTicks(2);

        var lines = new List<WGShipRefitPrototype>();
        var balance = 0;
        var price = 0;
        var seconds = 0;
        var timing = server.ResolveDependency<IGameTiming>();
        TimeSpan start = default;
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            lines = comp.Refits.Select(id => protos.Index(id)).ToList();

            // The twin is taken through the lines one at a time, each paid in full from the tiers' own prices.
            var service = server.System<WGTradeMarketSystem>().ServicePrice(station, "WGTradeServiceDrydock");
            var expected = 0;
            foreach (var line in lines)
            {
                var survey = refits.Survey(twin, line, line.Tiers.Count);
                Assert.That(survey.Below, Is.Not.Empty, $"The test hull needs something for {line.ID}.");
                var cost = 0;
                foreach (var target in survey.Below)
                {
                    for (var reached = 0; reached < target.Lacking.Length; reached++)
                        cost += target.Lacking[reached] * line.Tiers.Skip(reached).Sum(tier => tier.Price);

                    refits.Apply(line, target.Entity, line.Tiers.Count);
                }

                expected += (int) MathF.Ceiling(cost * service);
            }

            var picks = lines.Select(line => (line.ID, line.Tiers.Count)).ToList();
            var quote = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false);
            price = quote.Price;
            seconds = quote.Seconds;
            start = timing.CurTime;
            Assert.Multiple(() =>
            {
                Assert.That(quote.Denial, Is.Null);
                Assert.That(price, Is.EqualTo(expected), "One job should cost what the lines cost one by one.");
                Assert.That(quote.Lines.Keys, Is.EquivalentTo(lines.Select(line => line.ID)));
                Assert.That(quote.Seconds, Is.GreaterThan(0).And.LessThanOrEqualTo(300));
            });

            balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            Order(pair, console, payer, WGRefitBundle.Key(picks, price - 1));
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "An order confirmed at a lower price should be refused.");
            Assert.That(em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(balance));

            Order(pair, console, payer, WGRefitBundle.Key(picks, price));
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start.");
        });

        await DrydockTest.RunUntil(pair, 2400, 5, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "The job should finish.");
            Assert.That((timing.CurTime - start).TotalSeconds, Is.LessThanOrEqualTo(seconds), "The job should keep the time it was quoted at.");
            Assert.Multiple(() =>
            {
                Assert.That(balance - em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(price), "The payer should pay the quoted price.");
                foreach (var line in lines)
                {
                    Assert.That(refits.Survey(ship, line, line.Tiers.Count).Below, Is.Empty, $"{line.ID} should be fitted.");
                    if (line.Effect.Owned)
                        Assert.That(refits.GetRefit(ship, line.ID).Tier, Is.EqualTo(line.Tiers.Count), $"The ship should own {line.ID}.");
                }

                Assert.That(Count(pair, ship, "WGWallDurasteel"), Is.EqualTo(3), "Every wall should go all the way to durasteel.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The quoted time holds for a few units on the yard's own power, which takes a while to come up: one unit is a whole
    /// turn for one crane, and so is a fifth one for four cranes.
    /// </summary>
    [TestCase(1, TestName = "TheQuotedTimeHoldsForOneWall")]
    [TestCase(5, TestName = "TheQuotedTimeHoldsForFiveWalls")]
    public async Task KeepsTheQuotedTime(int walls)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        EntityUid console = default, ship = default, payer = default;
        var cranes = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            cranes = Cranes(pair, console);
            ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 6);
            for (var i = 0; i < walls; i++)
            {
                DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(i, 3));
            }

            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await DrydockTest.RunUntil(pair, 45, 30, () => cranes.All(crane =>
            em.GetComponent<PowerConsumerComponent>(crane) is var consumer && consumer.ReceivedPower >= 0.95f * consumer.DrawRate));

        var seconds = 0;
        TimeSpan start = default;
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            var order = Quoted(pair, drydock, console, ship, payer);
            seconds = drydock.QuoteFitAll(console, comp, ship, payer, order, booked: false).Seconds;
            start = timing.CurTime;
            Order(pair, console, payer, order);
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start.");
        });
        await DrydockTest.RunUntil(pair, 2000, 5, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "The job should finish.");
            Assert.That((timing.CurTime - start).TotalSeconds, Is.LessThanOrEqualTo(seconds), "The job took longer than it was quoted at.");
            Assert.That(Count(pair, ship, "WGWallDurasteel"), Is.EqualTo(walls));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hull with far more walls than the cranes could visit one at a time is still done inside the limit.</summary>
    [Test]
    public async Task KeepsItsTimeLimitOnALargeHull()
    {
        const int size = 12;
        const float limit = 60f;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        EntityUid console = default, ship = default, payer = default;
        await server.WaitAssertion(() =>
        {
            (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, size);
            for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
            {
                DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(x, y));
            }

            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await server.WaitRunTicks(2);

        TimeSpan start = default;
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            Assert.That(comp.MaxFitAllDuration, Is.EqualTo(300f), "Fitting everything should take five minutes at most.");
            comp.MaxFitAllDuration = limit;

            start = timing.CurTime;
            Order(pair, console, payer, Quoted(pair, drydock, console, ship, payer));
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start.");
        });

        await DrydockTest.RunUntil(pair, 400, 10, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "The job should finish.");
            Assert.That((timing.CurTime - start).TotalSeconds, Is.LessThanOrEqualTo(limit + 1), "The job should keep its limit.");
            Assert.That(Count(pair, ship, "WGWallDurasteel"), Is.EqualTo(size * size), "Every wall should be fitted.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>When the ship leaves or the power goes halfway through, fitted walls stay and are paid, and the rest is refunded.</summary>
    [TestCase(false, false, TestName = "LeavingRefundsWhatIsNotFitted")]
    [TestCase(true, false, TestName = "PowerLossRefundsWhatIsNotFitted")]
    [TestCase(false, true, TestName = "AYardShortOfPartsRefundsWhatItTook")]
    public async Task CutShort(bool powerLoss, bool scarce)
    {
        const int walls = 12;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        EntityUid console = default, ship = default, payer = default;
        var cranes = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            (var station, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            if (scarce)
                MakeScarce(pair, station);

            cranes = Cranes(pair, console);
            ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 6);
            for (var i = 0; i < walls; i++)
            {
                DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(i % 6, i / 6 * 3));
            }

            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });

        float Power(EntityUid crane)
        {
            var consumer = em.GetComponent<PowerConsumerComponent>(crane);
            return consumer.ReceivedPower / consumer.DrawRate;
        }

        await DrydockTest.RunUntil(pair, 45, 30, () => cranes.All(crane => Power(crane) >= 0.95f));

        var balance = 0;
        var price = 0;
        await server.WaitAssertion(() =>
        {
            balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            Order(pair, console, payer, Quoted(pair, drydock, console, ship, payer));
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start.");
            price = balance - em.GetComponent<BankAccountComponent>(payer).Balance;
            Assert.That(price, Is.GreaterThan(0), "The job should be paid when it starts.");
        });

        await DrydockTest.RunUntil(pair, 2000, 2, () =>
            !em.TryGetComponent(console, out WGDrydockJobComponent? job) || job.Done > 0);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job ended before it could be cut short.");
            if (!powerLoss)
            {
                server.System<SharedTransformSystem>().SetWorldPosition(ship, DrydockTest.OutsideBayPos);
                return;
            }

            // A draw no generator meets leaves the cranes with next to nothing.
            em.GetComponent<WGDrydockConsoleComponent>(console).PowerAbortTime = 2f;
            foreach (var crane in cranes)
            {
                em.GetComponent<WGDrydockCraneComponent>(crane).WorkingLoad = 1e9f;
                em.GetComponent<PowerConsumerComponent>(crane).DrawRate = 1e9f;
            }
        });

        await DrydockTest.RunUntil(pair, 120, 10, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, "The job should be cut short.");
            var usual = walls * Plating.Sum(line => protos.Index<WGShipRefitPrototype>(line).Tiers[0].Price);
            Assert.That(price, Is.EqualTo(usual * (scarce ? 1.5 : 1.0)).Within(usual * 0.02));
            var fitted = Count(pair, ship, "WGWallDurasteel");
            Assert.Multiple(() =>
            {
                Assert.That(fitted, Is.GreaterThan(0).And.LessThan(walls), "Some walls should be fitted and some not.");
                Assert.That(Count(pair, ship, "WallSolid"), Is.EqualTo(walls - fitted), "No wall should be left half way.");
                Assert.That(balance - em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(price * (double) fitted / walls).Within(1),
                    "Only the fitted walls should be paid.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A repair cut short before anything was done costs its fee, at what the yard charges, and nothing else.</summary>
    [TestCase(false, TestName = "AnUndoneRepairCostsItsFee")]
    [TestCase(true, TestName = "AnUndoneRepairCostsItsFeeAtAYardShortOfParts")]
    public async Task UndoneRepair(bool scarce)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid station = default, console = default, payer = default, ship = default;
        var balance = 0;
        var fee = 0.0;
        await server.WaitAssertion(() =>
        {
            (station, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            if (scarce)
                MakeScarce(pair, station);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            ship = DrydockTest.CreateDamagedShip(pair, map.MapId);
            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            fee = drydock.RepairFee(ship, comp) * server.System<WGTradeMarketSystem>().ServicePrice(station, "WGTradeServiceDrydock");
            Assert.That(drydock.TryStartRepair(console, comp, ship, payer), Is.True);
            server.System<SharedTransformSystem>().SetWorldPosition(ship, DrydockTest.OutsideBayPos);
        });
        await DrydockTest.RunUntil(pair, 60, 10, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(balance - em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(fee).Within(1.5)));
        await pair.CleanReturnAsync();
    }

    /// <summary>An order for everything booked with the dockmaster starts as one job at its price once the ship is in the berth.</summary>
    [Test]
    public async Task CanBeBookedWithTheDockmaster()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid console = default, ship = default, payer = default;
        var balance = 0;
        var price = 0;
        await server.WaitAssertion(() =>
        {
            (var station, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            ship = DrydockTest.CreateShip(pair, map.MapId, DrydockTest.OutsideBayPos);
            BuildMixedHull(pair, ship);
            payer = DrydockTest.CreatePayer(pair, map.MapId);

            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            var picks = Plating.Select(line => (line, 1)).ToList();
            price = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: true).Price;
            balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            var op = DrydockTest.FindOperator(pair, station);
            drydock.Book(op, em.GetComponent<WGDrydockOperatorComponent>(op), ship, null, payer, WGRefitBundle.Key(picks, price));
            Assert.That(em.HasComponent<WGDrydockBookingComponent>(console), Is.True, "The order should be booked.");
            Assert.That(em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(balance), "Nothing should be paid yet.");
            server.System<SharedTransformSystem>().SetWorldPosition(ship, new Vector2(500.5f, -67f));
        });
        await DrydockTest.RunUntil(pair, 60, 10, () => em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.TryGetComponent(console, out WGDrydockJobComponent? job) && job.FitAll, Is.True, "The booked job should start.");
            Assert.That(price, Is.GreaterThan(0));
            Assert.That(balance - em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(price));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A mobile drydock takes the materials for every step, never more than it quoted, and gives back those of walls it
    /// didn't get to: into the crane, or as sheets beside it when nothing stores them.
    /// </summary>
    [TestCase(true, TestName = "CanBePaidInMaterials")]
    [TestCase(false, TestName = "MaterialsNothingStoresAreLeftByTheCrane")]
    public async Task PaidInMaterials(bool stored)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var materials = server.System<SharedMaterialStorageSystem>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        (EntityUid Grid, EntityUid Crane, EntityUid Console) yard = default;
        EntityUid ship = default, payer = default;
        await server.WaitAssertion(() =>
        {
            yard = MobileDrydockTest.SpawnMobileYard(pair, map.MapId);
            Assert.That(drydock.TryGetBerth(yard.Console, em.GetComponent<WGDrydockConsoleComponent>(yard.Console), out var berth));
            ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(1, 1));
            DrydockTest.PlaceOver(pair, ship, yard.Grid, berth.Area.Center);
            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await server.WaitRunTicks(2);
        await MobileDrydockTest.WaitForCranePower(pair, yard.Crane);

        // One wall through all three lines.
        var sheets = new Dictionary<string, int>();
        var bill = new Dictionary<string, int>();
        var before = new Dictionary<string, int>();
        await server.WaitAssertion(() =>
        {
            foreach (var (material, amount) in Plating.SelectMany(line => protos.Index<WGShipRefitPrototype>(line).Tiers[0].Materials))
                bill[material.Id] = bill.GetValueOrDefault(material.Id) + amount;
            Assert.That(materials.TryChangeMaterialAmount((yard.Crane, em.GetComponent<MaterialStorageComponent>(yard.Crane)),
                bill.ToDictionary(row => row.Key, row => row.Value * 2)), Is.True, "The crane should take its stock.");
            foreach (var material in bill.Keys)
                before[material] = materials.GetMaterialAmount(yard.Crane, material, localOnly: true);

            var comp = em.GetComponent<WGDrydockConsoleComponent>(yard.Console);
            var balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            var picks = Plating.Select(line => (line, 1)).ToList();
            var quote = drydock.QuoteFitAll(yard.Console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false);
            Assert.That(quote.Materials, Is.EquivalentTo(bill));

            var order = WGRefitBundle.Key(picks, 0, WGRefitBundle.Bill(quote.Materials, quote.Parts));
            var added = DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(3, 1));
            Order(pair, yard.Console, payer, order);
            Assert.That(em.HasComponent<WGDrydockJobComponent>(yard.Console), Is.False, "An order that now takes more than its bill should be refused.");
            foreach (var material in bill.Keys)
                Assert.That(materials.GetMaterialAmount(yard.Crane, material, localOnly: true), Is.EqualTo(before[material]), material);

            em.DeleteEntity(added);
            Order(pair, yard.Console, payer, order);
            Assert.That(em.TryGetComponent(yard.Console, out WGDrydockJobComponent? job) && job.PaidInMaterials, Is.True, "The job should start.");
            Assert.That(em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(balance), "Materials should pay for it.");
            foreach (var (material, amount) in bill)
                Assert.That(materials.GetMaterialAmount(yard.Crane, material, localOnly: true), Is.EqualTo(before[material] - amount), material);

            foreach (var material in bill.Keys)
                sheets[material] = InSheets(pair, material);
            if (!stored)
                em.RemoveComponent<MaterialStorageComponent>(yard.Crane);

            server.System<SharedTransformSystem>().SetWorldPosition(ship, new Vector2(2000f, 2000f));
        });
        await DrydockTest.RunUntil(pair, 60, 10, () => !em.HasComponent<WGDrydockJobComponent>(yard.Console));

        await server.WaitAssertion(() =>
        {
            foreach (var (material, amount) in before)
            {
                if (stored)
                    Assert.That(materials.GetMaterialAmount(yard.Crane, material, localOnly: true), Is.EqualTo(amount), material);
                
                // What is short of a whole sheet can't be left out.
                var whole = bill[material] - bill[material] % materials.GetSheetVolume(protos.Index<MaterialPrototype>(material));
                Assert.That(InSheets(pair, material) - sheets[material], Is.EqualTo(stored ? 0 : whole), $"{material} in sheets");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>How much of a material lies about in sheets.</summary>
    private static int InSheets(TestPair pair, string material)
    {
        var em = pair.Server.EntMan;
        var total = 0;
        var query = em.EntityQueryEnumerator<StackComponent, PhysicalCompositionComponent>();
        while (query.MoveNext(out _, out var stack, out var composition))
        {
            total += stack.Count * composition.MaterialComposition.GetValueOrDefault(material);
        }

        return total;
    }

    /// <summary>A customer with a price of their own pays for each line what it would cost them alone, to the thaler.</summary>
    [Test]
    public async Task ACustomersPriceIsRoundedByTheLine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var (station, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            var ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(1, 1));
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            var picks = Plating.Select(line => (line, 1)).ToList();
            var usual = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false).Lines.Values.ToList();

            // A rate at which rounding the lines and rounding their total come out differently.
            int Rated(int price, float rate) => (int) MathF.Round(price * rate);
            var multiplier = Enumerable.Range(501, 498).Select(i => i / 1000f)
                .First(rate => usual.Sum(price => Rated(price, rate)) != Rated(usual.Sum(), rate));
            var expected = usual.Sum(price => Rated(price, multiplier));

            // The test's player is an admin, whom a commanded ship serves free by default.
            var command = em.EnsureComponent<WGShipCommandComponent>(station);
            command.AdminsServedFree = false;
            command.PriceRules.Add(new WGShipPriceRule { Name = "test", Multiplier = multiplier });
            var quote = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false);
            Assert.That(quote.Price, Is.EqualTo(expected), "The quote should add up the lines as they are sold one by one.");

            var balance = em.GetComponent<BankAccountComponent>(payer).Balance;
            Order(pair, console, payer, WGRefitBundle.Key(picks, quote.Price));
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The job should start at the quoted price.");
            Assert.That(balance - em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(expected), "The charge should match the quote.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With a side picked on every plating line, only the walls on that side are raised and paid.</summary>
    [Test]
    public async Task CanPlateOneSide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var protos = server.ResolveDependency<IPrototypeManager>();

        EntityUid console = default, ship = default, payer = default;
        await server.WaitAssertion(() =>
        {
            (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            // Two walls to the front, one to the back.
            ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(2, 4));
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(1, 4));
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(2, 0));
            payer = DrydockTest.CreatePayer(pair, map.MapId);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            var picks = Plating.Select(line => (WGRefitSideOrder.Key(line, WGRefitSide.Front), 1)).ToList();
            var quote = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false);
            var each = Plating.Sum(line => protos.Index<WGShipRefitPrototype>(line).Tiers[0].Price);
            Assert.That(quote.Price, Is.EqualTo(2 * each), "Only the front should be paid.");
            Order(pair, console, payer, WGRefitBundle.Key(picks, quote.Price));
        });
        await DrydockTest.RunUntil(pair, 300, 10, () => !em.HasComponent<WGDrydockJobComponent>(console));

        await server.WaitAssertion(() =>
        {
            Assert.That(Count(pair, ship, "WGWallDurasteel"), Is.EqualTo(2), "The front should be durasteel.");
            Assert.That(Count(pair, ship, "WallSolid"), Is.EqualTo(1), "The back should be as it was.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An order made for one ship is refused once another one has the berth, for one refit and for everything.</summary>
    [Test]
    public async Task AnOrderIsForOneShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            foreach (var crane in Cranes(pair, console))
                em.RemoveComponent<PowerConsumerComponent>(crane);

            var gone = DrydockTest.CreateShip(pair, map.MapId, DrydockTest.OutsideBayPos);
            DrydockTest.SetFloor(pair, gone, 2);
            var ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(1, 1));
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var balance = em.GetComponent<BankAccountComponent>(payer).Balance;

            foreach (var order in new[] { Plating[0], Quoted(pair, drydock, console, ship, payer) })
            {
                DrydockTest.RaiseUiMessage(pair, console, WGDrydockConsoleUiKey.Key,
                    new WGDrydockUpgradeMessage(order) { Ship = em.GetNetEntity(gone) }, payer);
                Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.False, order);
                Assert.That(em.GetComponent<BankAccountComponent>(payer).Balance, Is.EqualTo(balance), order);
            }

            DrydockTest.RaiseUiMessage(pair, console, WGDrydockConsoleUiKey.Key,
                new WGDrydockUpgradeMessage(Quoted(pair, drydock, console, ship, payer)) { Ship = em.GetNetEntity(ship) }, payer);
            Assert.That(em.HasComponent<WGDrydockJobComponent>(console), Is.True, "The right ship's order should start.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// However often a customer asks for a price, it is worked out now and then, and always for their last request. A request
    /// for another berth waits its turn instead of taking the first one's place.
    /// </summary>
    [Test]
    public async Task QuotesAreThrottled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var drydock = server.System<WGDrydockSystem>();
        var answers = new List<int>();
        var customer = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            customer = server.EntMan.Spawn();
            for (var i = 0; i < 20; i++)
            {
                var request = i;
                drydock.RequestFitAllQuote(customer, customer, customer, () => answers.Add(request));
            }
        });
        await server.WaitRunTicks(3);
        Assert.That(answers, Is.EqualTo(new[] { 19 }));

        await server.WaitPost(() => drydock.RequestFitAllQuote(customer, customer, customer, () => answers.Add(20)));
        await server.WaitRunTicks(3);
        Assert.That(answers, Has.Count.EqualTo(1), "The next answer should wait.");
        await server.WaitRunTicks(60);
        Assert.That(answers, Is.EqualTo(new[] { 19, 20 }), "The last request should be answered in the end.");

        await server.WaitPost(() =>
        {
            var berth = server.EntMan.Spawn();
            drydock.RequestFitAllQuote(customer, customer, customer, () => answers.Add(21));
            drydock.RequestFitAllQuote(customer, customer, berth, () => answers.Add(22));
        });
        await server.WaitRunTicks(3);
        Assert.That(answers, Has.Count.EqualTo(3), "Two berths should be answered one at a time.");
        await server.WaitRunTicks(60);
        Assert.That(answers, Is.EqualTo(new[] { 19, 20, 21, 22 }), "Each berth's request should be answered.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A wall is only raised by the lines that were picked.</summary>
    [Test]
    public async Task SkipsLinesThatWereNotPicked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            var ship = DrydockTest.CreateShip(pair, map.MapId);
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(1, 1));
            var payer = DrydockTest.CreatePayer(pair, map.MapId);

            WGDrydockFitAllQuote Quote(params string[] lines)
            {
                return drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(lines.Select(line => (line, 1)).ToList()), booked: false);
            }

            Assert.Multiple(() =>
            {
                Assert.That(Quote(Plating[0], Plating[2]).Lines.Keys, Is.EquivalentTo(new[] { Plating[0] }),
                    "Durasteel goes on plastitanium, which wasn't picked.");
                Assert.That(Quote(Plating[2], Plating[1], Plating[0]).Lines.Keys, Is.EquivalentTo(Plating), "The order picked in shouldn't matter.");
                Assert.That(Quote(Plating[2]).Denial, Is.Not.Null, "Nothing to fit should be refused.");
                Assert.That(Quote(Plating[0], Plating[0]).Denial, Is.Not.Null, "A line can't be named twice.");
                Assert.That(Quote("WGNoSuchRefit").Denial, Is.Not.Null, "A line the console doesn't sell should be refused.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An order for every plating line, confirmed at the price quoted for it.</summary>
    private static string Quoted(TestPair pair, WGDrydockSystem drydock, EntityUid console, EntityUid ship, EntityUid payer)
    {
        var picks = Plating.Select(line => (line, 1)).ToList();
        var comp = pair.Server.EntMan.GetComponent<WGDrydockConsoleComponent>(console);
        var quote = drydock.QuoteFitAll(console, comp, ship, payer, WGRefitBundle.Key(picks), booked: false);
        Assert.That(quote.Denial, Is.Null);
        return WGRefitBundle.Key(picks, quote.Price);
    }

    private static void Order(TestPair pair, EntityUid console, EntityUid payer, string order)
    {
        DrydockTest.RaiseUiMessage(pair, console, WGDrydockConsoleUiKey.Key, new WGDrydockUpgradeMessage(order), payer);
    }

    /// <summary>A hull with work for every line: thrusters, a gyroscope, a SMES and walls.</summary>
    private static void BuildMixedHull(TestPair pair, EntityUid ship)
    {
        DrydockTest.SetFloor(pair, ship, 7);
        DrydockTest.SpawnAnchored(pair, ship, "Thruster", new Vector2i(0, 1));
        DrydockTest.SpawnAnchored(pair, ship, "Thruster", new Vector2i(2, 1));
        DrydockTest.SpawnAnchored(pair, ship, "Gyroscope", new Vector2i(4, 1));
        DrydockTest.SpawnAnchored(pair, ship, "SMESBasic", new Vector2i(6, 1));
        for (var x = 0; x < 3; x++)
        {
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", new Vector2i(x, 5));
        }
    }

    /// <summary>Leaves a yard with so few ship components that its services cost half as much again.</summary>
    private static void MakeScarce(TestPair pair, EntityUid station)
    {
        var market = pair.Server.System<WGTradeMarketSystem>();
        pair.Server.EntMan.EnsureComponent<WGTradeStationComponent>(station).Id = "WGDrydock";
        var profile = market.Profile(station);

        // The price rises with the square of what is missing.
        var missing = Math.Sqrt(0.5 / profile.ScarcityPremium);
        market.SetVendorStock(station, "TradeGoodShipComponents", (int) Math.Round(profile.StockTarget * (1 - missing)));
        Assert.That(market.ServicePrice(station, "WGTradeServiceDrydock"), Is.EqualTo(1.5f).Within(0.03f));
    }

    private static List<EntityUid> Cranes(TestPair pair, EntityUid console)
    {
        return pair.Server.System<WGDrydockSystem>().LinkedCranes(console);
    }

    /// <summary>How many of a prototype are anchored on a grid.</summary>
    private static int Count(TestPair pair, EntityUid grid, string proto)
    {
        var em = pair.Server.EntMan;
        var count = 0;
        var children = em.GetComponent<TransformComponent>(grid).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (em.GetComponent<TransformComponent>(uid).Anchored && em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == proto)
                count++;
        }

        return count;
    }
}
