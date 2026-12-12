using System.Collections.Generic;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Construction;
using Content.Server.Cargo.Systems;
using Content.Shared._Mono.VendingMachine;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Construction;

/// <summary>
/// A bought flatpack resells for 80% of what was paid, so reselling never profits; any other flatpack keeps its
/// normal price (#416).
/// </summary>
[TestFixture]
[TestOf(typeof(WGFlatpackPriceSystem))]
public sealed class WGFlatpackResaleTest
{
    private const string Flatpack = "WeaponTurretPinholeFlatpack";

    [Test]
    public async Task BoughtFlatpackResellsForEightyPercent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pricing = server.System<PricingSystem>();
            var found = server.EntMan.SpawnEntity(Flatpack, map.GridCoords);
            Assert.That(server.System<WGFlatpackPriceSystem>().ResalePrice(found), Is.Null,
                "A flatpack nobody bought should keep its normal price.");
            Assert.That(pricing.GetPrice(found), Is.LessThan(10000), "A found Pinhole flatpack shouldn't be priced like the turret.");

            var bought = server.EntMan.SpawnEntity(Flatpack, map.GridCoords);
            server.EntMan.AddComponent<VendingMachinePurchaseComponent>(bought).OriginalPurchasePrice = 750;
            Assert.That(pricing.GetPrice(bought), Is.EqualTo(600).Within(0.01), "A bought flatpack should resell for 80% of what was paid.");

            // A high-market console pays 1.25x; the bought flatpack's share of that bonus is held back, the found one's isn't.
            var goods = new HashSet<EntityUid> { found, bought };
            var sale = new WGPalletSaleEvent(goods, map.Grid, Modifier: 1.25);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref sale);
            Assert.That(sale.Cut, Is.EqualTo(150).Within(0.01),
                "A sale console's market bonus shouldn't lift a bought flatpack above 80% of what was paid.");

            var lowSale = new WGPalletSaleEvent(goods, map.Grid, Modifier: 0.85);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref lowSale);
            Assert.That(lowSale.Cut, Is.Zero, "A low-market console shouldn't hold anything back.");
        });

        await pair.CleanReturnAsync();
    }
}
