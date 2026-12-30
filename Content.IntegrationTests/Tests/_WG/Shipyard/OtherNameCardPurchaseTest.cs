#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._NF.Shipyard.BUI;
using Content.Client._NF.Shipyard.UI;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Systems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>A ship goes onto an ID under another name only for a buyer who was shown that name.</summary>
[TestFixture]
[TestOf(typeof(ShipyardSystem))]
public sealed class OtherNameCardPurchaseTest
{
    private const string VesselProto = "Guppy";
    private const string Holder = "Marlowe Quist";

    [Test]
    public async Task AnotherNamesCardNeedsTheNameSent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var card = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            (console, customer, card) = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session);
            Assert.That(entMan.System<SharedIdCardSystem>().TryChangeFullName(card, Holder), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var shipyard = entMan.System<ShipyardSystem>();
            var price = server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>(VesselProto).Price;
            var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
            if (bank.Balance < price)
                Assert.That(entMan.System<BankSystem>().TryBankDeposit(customer, price, tax: false), Is.True, "Could not fund the account.");
            var before = bank.Balance;
            var refusal = loc.GetString("wg-shipyard-wrong-card", ("name", Holder));

            IronmanShipPurchaseTest.OpenListing(entMan, console, customer);
            foreach (var sent in new[] { null, "Somebody Else" })
            {
                shipyard.LastConsolePopup = null;
                IronmanShipPurchaseTest.Purchase(entMan, console, customer, sent);

                Assert.That(shipyard.LastConsolePopup, Is.EqualTo(refusal), $"Sending '{sent}' should not buy onto {Holder}'s ID.");
                Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), Is.False);
                Assert.That(bank.Balance, Is.EqualTo(before));
            }

            // The buyer's own card needs no name sent.
            var own = entMan.GetComponent<MetaDataComponent>(customer).EntityName;
            Assert.That(entMan.System<SharedIdCardSystem>().TryChangeFullName(card, own), Is.True);
            IronmanShipPurchaseTest.Purchase(entMan, console, customer);
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), Is.True,
                $"The buyer's own card was refused; the console said: {shipyard.LastConsolePopup}");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The menu names the card's holder under the ID button and on each Purchase button's second press.</summary>
    [Test]
    public async Task TheMenuNamesWhoGetsTheDeed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var menu = new ShipyardConsoleMenu(new ShipyardConsoleBoundUserInterface(EntityUid.Invalid, ShipyardConsoleUiKey.Shipyard));
            menu.PopulateProducts(new List<string> { VesselProto }, new List<string>(), false, true);
            var state = new ShipyardConsoleInterfaceState(0, 0, true, null, 0, true, (byte) ShipyardConsoleUiKey.Shipyard,
                (new List<string> { VesselProto }, new List<string>()), "Shipyard", false, 1f) { WGTargetIdName = Holder };

            menu.UpdateState(state);

            Assert.That(menu.WgForName, Is.EqualTo(Holder));
            Assert.That(menu.WgDeedFor.Visible, Is.True);
            Assert.That(Rows(menu).Single().Purchase.ConfirmationText,
                Is.EqualTo(Loc.GetString("wg-shipyard-confirm-for", ("name", Holder))));
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<VesselRow> Rows(Control control)
    {
        if (control is VesselRow row)
            yield return row;

        foreach (var child in control.Children)
        {
            foreach (var nested in Rows(child))
            {
                yield return nested;
            }
        }
    }
}
