using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.RoundAllowance;
using Content.Server.Cargo.Systems;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.RoundAllowance;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>A chop shop pays no more than its cap for a ship no player bought, whatever is done to the hull first.</summary>
[TestFixture]
[TestOf(typeof(WGHullAccountComponent))]
public sealed class CapturedHullTest
{
    /// <summary>A design whose share of the list price is far over the cap.</summary>
    private const string Design = "WGTestCapturedHull";
    private const int Price = 5_000_000;
    private const int Cap = 500_000;
    private const int Full = 4_000_000;

    [TestPrototypes]
    private const string Prototypes = @"
- type: vessel
  id: WGTestCapturedHull
  parent: Guppy
  price: 5000000
  purchasable: false
";

    /// <summary>
    /// The cap holds for a plain captured hull and survives everything that takes its encounter mark off: using the deed, a
    /// deed in a player's name, boarders seizing it.
    /// </summary>
    [Test]
    public async Task CapSurvivesDeedsAndClaims()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var chop = Chop(pair, map.MapId);
            var ship = Hull(pair, map.MapId, new Vector2(100f, 0f));
            var encounter = em.Spawn(null, new MapCoordinates(0, 0, map.MapId));
            var state = em.AddComponent<WGEncounterComponent>(encounter);
            state.Prototype = "WGEncounterPirateRaiders";
            state.Ships["lead"] = new WGEncounterShipState { Grid = ship };
            // A second ship keeps the encounter going once the first is free.
            state.Ships["wing"] = new WGEncounterShipState { Grid = Hull(pair, map.MapId, new Vector2(400f, 0f)) };
            var marker = em.AddComponent<WGEncounterGridComponent>(ship);
            marker.Encounter = encounter;
            marker.Key = "lead";
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Cap), "An encounter's ship paid over the cap.");

            Assert.That(server.System<WGEncounterSystem>().Free(ship), Is.True);
            Assert.That(em.HasComponent<WGEncounterGridComponent>(ship), Is.False, "Precondition: the deed takes the encounter mark off.");
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Cap), "Using the deed lifted the cap.");

            em.AddComponent<ShuttleDeedComponent>(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Cap), "A deed lifted the cap.");
            em.EnsureComponent<WGCrewSeizedHullComponent>(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Cap));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship a player bought breaks for its full share, also when it is stolen, seized by NPCs or cut up.</summary>
    [Test]
    public async Task BoughtShipsAreNeverCapped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var chop = Chop(pair, map.MapId);
            var ship = Hull(pair, map.MapId, new Vector2(100f, 0f));
            drydock.MarkBought(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Full));

            em.EnsureComponent<WGCrewSeizedHullComponent>(ship);
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Full), "A bought ship NPCs seized was capped.");

            var piece = Split(pair, ship, map.MapId, new Vector2(200f, 0f));
            Assert.That(drydock.IsBought(piece), Is.True, "A piece of a bought ship isn't bought.");
            Assert.That(drydock.ChopPayout(chop, piece), Is.EqualTo(Full / 2).Within(1));
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Full / 2).Within(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A captured hull cut into pieces has one cap between them, also for pieces of pieces, once the hull itself is gone, and
    /// without a list price, when each piece is appraised by itself.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task PiecesShareOneCap(bool listed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var chop = Chop(pair, map.MapId);
            var ship = Hull(pair, map.MapId, new Vector2(100f, 0f), listed);
            if (!listed)
            {
                // Appraised by its fittings: the cap is set under what each piece's are worth.
                DrydockTest.SpawnAnchored(pair, ship, "Autolathe", new Vector2i(1, 1));
                chop.CapturedCap = 10;
            }

            var cap = chop.CapturedCap;
            var piece = Split(pair, ship, map.MapId, new Vector2(200f, 0f));
            var crumb = Split(pair, piece, map.MapId, new Vector2(300f, 0f));
            if (!listed)
            {
                DrydockTest.SpawnAnchored(pair, piece, "Autolathe", new Vector2i(1, 1));
                DrydockTest.SpawnAnchored(pair, crumb, "Autolathe", new Vector2i(1, 1));
            }

            var account = em.GetComponent<WGHullAccountComponent>(ship).Account;
            Assert.Multiple(() =>
            {
                Assert.That(em.GetComponent<WGHullAccountComponent>(piece).Account, Is.SameAs(account));
                Assert.That(em.GetComponent<WGHullAccountComponent>(crumb).Account, Is.SameAs(account));
                Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(cap));
                Assert.That(drydock.ChopPayout(chop, piece), Is.EqualTo(cap), "Each may use the cap while nobody else has.");
            });

            // The hull is broken for all of it; nothing is left for what was cut off first.
            account.Used = cap - 3;
            Assert.That(drydock.ChopPayout(chop, piece), Is.EqualTo(3));
            account.Used = cap;
            em.DeleteEntity(ship);
            Assert.That(drydock.ChopPayout(chop, piece), Is.Zero, "A piece paid after the ship had used up its cap.");
            Assert.That(drydock.ChopPayout(chop, crumb), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A captured hull prints its capped price and not a thaler more, the console says so before the break, and a berth that
    /// works on another piece at the same time takes its share out of the same cap.
    /// </summary>
    [TestCase(0)]
    [TestCase(200_000)]
    public async Task BreakPrintsTheCappedPrice(int elsewhere)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        await server.WaitAssertion(() =>
        {
            (console, crane, ship) = ChopShopTest.SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = Design;
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);
        await server.WaitAssertion(() =>
        {
            drydock.UpdateUi(console, force: true);
            Assert.That(server.System<SharedUserInterfaceSystem>().TryGetUiState<WGDrydockConsoleState>(console,
                WGDrydockConsoleUiKey.Key, out var state), Is.True);
            Assert.That(state!.BreakCash, Is.EqualTo(Cap), "The console quoted more than it pays.");
            Assert.That(state.BreakCap, Is.EqualTo(Cap), "The console didn't say why the price is low.");
            Assert.That(drydock.TryStartBreak(console, em.GetComponent<WGDrydockConsoleComponent>(console), ship, actor), Is.True);
            // Another berth prints for another piece meanwhile.
            em.EnsureComponent<WGHullAccountComponent>(ship).Account.Used += elsewhere;
        });

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(ship), Is.True, "The hull should be gone.");
            Assert.That(ChopShopTest.ThalersOn(pair, yard, out _), Is.EqualTo(Cap - elsewhere));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Guns off a captured ship sell as cargo out of the ship's one cap: what they fetched comes off the hull's price, and
    /// once the cap is used up they fetch nothing. A gun off no captured ship sells as ever.
    /// </summary>
    [Test]
    public async Task GunsShareTheCapOfTheirShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var guns = server.System<WGCapturedGunSystem>();
        const string cannon = "WeaponTurretTartarus";

        await server.WaitAssertion(() =>
        {
            var chop = Chop(pair, map.MapId);
            var ship = Hull(pair, map.MapId, new Vector2(100f, 0f));
            var mounted = new HashSet<EntityUid>();
            for (var i = 0; i < 4; i++)
            {
                mounted.Add(em.SpawnAttachedTo(cannon, new EntityCoordinates(ship, i + 0.5f, 0.5f)));
            }

            guns.MarkGuns(ship);
            var price = em.System<PricingSystem>().GetPrice(mounted.First(), false);
            Assert.That(price, Is.InRange(170_000, 180_000), "Precondition: four of these are worth more than the cap.");

            // One sold: the hull has that much less to pay.
            var first = mounted.First();
            Assert.That(Sell(first), Is.EqualTo(price).Within(1));
            Assert.That(drydock.ChopPayout(chop, ship), Is.EqualTo(Cap - price).Within(1));

            // The mark goes along into a flatpack and out of it.
            var packed = em.SpawnAttachedTo(cannon, new EntityCoordinates(ship, 2.5f, 2.5f));
            var last = mounted.Last();
            guns.Carry(last, packed);
            mounted.Remove(first);
            mounted.Remove(last);
            mounted.Add(packed);
            Assert.That(Sell(mounted.ToArray()), Is.EqualTo(Cap - price).Within(2), "Three guns more sold for more than the cap left.");
            Assert.That(drydock.ChopPayout(chop, ship), Is.Zero.Or.EqualTo(1));
            Assert.That(Sell(last), Is.LessThanOrEqualTo(1), "A gun sold after the cap was used up.");

            var free = em.SpawnAttachedTo(cannon, map.GridCoords);
            Assert.That(Sell(free), Is.EqualTo(price).Within(1), "A gun of nobody's was capped.");
            em.DeleteEntity(free);
        });

        await pair.CleanReturnAsync();

        double Sell(params EntityUid[] goods)
        {
            var sale = new WGPalletSaleEvent(goods.ToHashSet(), map.Grid.Owner);
            em.EventBus.RaiseEvent(EventSource.Local, ref sale);
            return goods.Sum(uid => em.System<PricingSystem>().GetPrice(uid, false)) - sale.Cut;
        }
    }

    /// <summary>
    /// The breaker's round allowance lowers what a captured hull pays, fixed when the break starts, and only what the cranes
    /// broke is counted. A ship a player bought pays in full and isn't counted.
    /// </summary>
    [TestCase(false, true, 180_000)]
    [TestCase(false, false, Cap)]
    [TestCase(true, true, Full)]
    public async Task AllowanceLowersThePay(bool bought, bool limited, int expected)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var allowance = server.System<WGAllowanceSystem>();
        var user = pair.Player!.UserId;

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        await server.WaitAssertion(() =>
        {
            allowance.Reset();
            server.CfgMan.SetCVar(WGAllowanceCVars.CapturedHulls, limited);
            // 100,000 in full, 100,000 at half and the other 300,000 of the cap at a tenth.
            server.CfgMan.SetCVar(WGAllowanceCVars.PlayerStep, 100_000);
            (console, crane, ship) = ChopShopTest.SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = Design;
            if (bought)
                drydock.MarkBought(ship);
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, actor);
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);
        await server.WaitAssertion(() =>
        {
            Assert.That(drydock.TryStartBreak(console, em.GetComponent<WGDrydockConsoleComponent>(console), ship, actor), Is.True);
            Assert.That(em.GetComponent<WGChopPayComponent>(console).Pay, Is.EqualTo(expected), "The price wasn't fixed at the start.");
        });

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await server.WaitAssertion(() =>
        {
            Assert.That(ChopShopTest.ThalersOn(pair, yard, out _), Is.EqualTo(expected));
            Assert.That(allowance.View(user)!.Player.Counted, Is.EqualTo(bought || !limited ? 0 : Cap));
            allowance.Reset();
        });

        await pair.CleanReturnAsync();
    }

    private static WGDrydockChopShopComponent Chop(TestPair pair, MapId map)
    {
        var em = pair.Server.EntMan;
        var chop = em.GetComponent<WGDrydockChopShopComponent>(em.Spawn("WGComputerChopShop", new MapCoordinates(0, 0, map)));
        Assert.That(chop.CapturedCap, Is.EqualTo(Cap));
        return chop;
    }

    private static EntityUid Hull(TestPair pair, MapId map, Vector2 at, bool listed = true)
    {
        var ship = DrydockTest.CreateShip(pair, map, at);
        DrydockTest.SetFloor(pair, ship, 4);
        if (listed)
            pair.Server.EntMan.AddComponent<VesselComponent>(ship).VesselId = Design;
        return ship;
    }

    /// <summary>Tells the systems that half of a hull broke off as a grid of its own, which it returns.</summary>
    private static EntityUid Split(TestPair pair, EntityUid hull, MapId map, Vector2 at)
    {
        var piece = DrydockTest.CreateShip(pair, map, at);
        DrydockTest.SetFloor(pair, piece, 4);
        var split = new GridSplitEvent(new[] { piece }, hull);
        pair.Server.EntMan.EventBus.RaiseLocalEvent(hull, ref split, true);
        return piece;
    }
}
