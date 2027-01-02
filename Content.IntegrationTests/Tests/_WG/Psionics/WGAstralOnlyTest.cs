#nullable enable
using System.Linq;
using Content.Server._WG.Psionics;
using Content.Server.Power.Components;
using Content.Server.VendingMachines;
using Content.Shared._WG.Psionics.Clothing;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Power.EntitySystems;
using Content.Shared.VendingMachines;
using Content.Shared._Mono.Economy.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The ASF drobe gives an Astral's suit, gloves and boots to an Astral, and to nobody else by any way.</summary>
[TestFixture]
[TestOf(typeof(WGAstralOnlyComponent))]
public sealed class WGAstralOnlyTest
{
    private const string Drobe = "WGAsfDrobe";
    private const string Suit = "WGClothingUniformJumpsuitEsperAstral";
    private static readonly string[] Set = { Suit, "WGClothingHandsEsperAstral", "WGClothingShoesEsperAstral" };

    [Test]
    public async Task TheDrobeSellsThemToAnAstralAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var vending = server.System<VendingMachineSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var id in Set)
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>(id).HasComp<WGAstralOnlyComponent>(entMan.ComponentFactory), id);

                var drobe = SpawnDrobe(out var vendor);
                var entry = vending.GetAllInventory(drobe, vendor).Single(e => e.ID == id);
                var stock = entry.Amount;
                var customer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

                vending.AuthorizedVend(drobe, customer, entry.Type, id, vendor);
                Assert.That(vendor.Ejecting, Is.False, $"{id} went to somebody who is no Esper.");

                var psion = psionics.MakePsion(customer, 6, "WGPsionicHush")!.Value;
                vending.AuthorizedVend(drobe, customer, entry.Type, id, vendor);
                Assert.That(vendor.Ejecting, Is.False, $"{id} went to an Esper at the top who isn't Astral.");
                Assert.That(entry.Amount, Is.EqualTo(stock));

                psionics.SetAstral(psion, true);
                vending.AuthorizedVend(drobe, customer, entry.Type, id, vendor);
                Assert.That(vendor.Ejecting, $"{id} was refused to an Astral.");
                Assert.That(vendor.NextItemToEject, Is.EqualTo(id));
                Assert.That(entry.Amount, Is.EqualTo(stock - 1));
                psionics.SetAstral(psion, false);
            }
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid SpawnDrobe(out VendingMachineComponent vendor)
        {
            var drobe = entMan.SpawnAttachedTo(Drobe, map.GridCoords);
            entMan.RemoveComponent<AccessReaderComponent>(drobe);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(drobe, false);
            entMan.GetComponent<ApcPowerReceiverComponent>(drobe).Powered = true;
            vendor = entMan.GetComponent<VendingMachineComponent>(drobe);
            var cash = entMan.SpawnAttachedTo("SpaceCash100000", map.GridCoords);
            var slot = entMan.GetComponent<CreditReceiverComponent>(drobe).CashSlotName;
            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(drobe, slot, cash, null));
            return drobe;
        }
    }

    [Test]
    public async Task AKickedDrobeKeepsThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var vending = server.System<VendingMachineSystem>();

        await server.WaitAssertion(() =>
        {
            var drobe = entMan.SpawnAttachedTo(Drobe, map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(drobe, false);
            entMan.GetComponent<ApcPowerReceiverComponent>(drobe).Powered = true;
            var vendor = entMan.GetComponent<VendingMachineComponent>(drobe);

            // Only the Astral's clothes and one beret are left, so whatever falls out has to be the beret.
            const string beret = "WGAsfClothingHeadBeret";
            foreach (var entry in vending.GetAllInventory(drobe, vendor).Where(e => !Set.Contains(e.ID)))
                entry.Amount = entry.ID == beret ? 1u : 0u;

            vending.EjectRandom(drobe, throwItem: false, forceEject: true, vendor);
            Assert.That(vending.GetAvailableInventory(drobe, vendor).Select(e => e.ID), Is.EquivalentTo(Set), "the beret should have come out.");
            vending.EjectRandom(drobe, throwItem: false, forceEject: true, vendor);
            Assert.That(vending.GetAvailableInventory(drobe, vendor).Select(e => e.ID), Is.EquivalentTo(Set));
            Assert.That(entMan.EntityQuery<WGAstralOnlyComponent>(), Is.Empty, "a kick got an Astral's clothes out.");
        });
        await pair.CleanReturnAsync();
    }
}
