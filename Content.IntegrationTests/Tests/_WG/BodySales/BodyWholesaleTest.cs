#nullable enable
using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.Cargo.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.BodySales;

/// <summary>A whole body sells wholesale, while organs taken out of it and what it wears sell in full.</summary>
[TestFixture]
[TestOf(typeof(PricingSystem))]
public sealed class BodyWholesaleTest
{
    private const string Body = "MobHuman";
    private const string Hat = "ClothingHeadHatWelding";

    [Test]
    public async Task OrgansSellWholesaleInsideABodyAndInFullOutside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var pricing = server.System<PricingSystem>();
        var bodies = server.System<BodySystem>();
        var inventory = server.System<InventorySystem>();
        var mobState = server.System<MobStateSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Only a dead body sells, and losing an organ can't then change its own price by killing it.
            var body = em.SpawnEntity(Body, map.GridCoords);
            mobState.ChangeMobState(body, MobState.Dead);
            var organ = bodies.GetBodyOrgans(body).Select(o => o.Id).First(o => pricing.GetPrice(o) > 0);
            var organPrice = pricing.GetPrice(organ);

            var whole = pricing.GetPrice(body);
            Assert.That(bodies.RemoveOrgan(organ), Is.True, "The organ should come out.");
            var without = pricing.GetPrice(body);
            Assert.Multiple(() =>
            {
                Assert.That(whole - without, Is.EqualTo(organPrice * PricingSystem.WgBodyWholesale).Within(0.01),
                    "An organ in a body should count at the wholesale share.");
                Assert.That(pricing.GetPrice(organ), Is.EqualTo(organPrice).Within(0.01), "A loose organ should sell in full.");
            });

            var hat = em.SpawnEntity(Hat, map.GridCoords);
            var hatPrice = pricing.GetPrice(hat);
            Assert.That(inventory.TryEquip(body, hat, "head", silent: true, force: true), Is.True, "The hat should go on.");
            Assert.That(pricing.GetPrice(body) - without, Is.EqualTo(hatPrice).Within(0.01), "What a body wears should sell in full.");
        });

        await pair.CleanReturnAsync();
    }
}
