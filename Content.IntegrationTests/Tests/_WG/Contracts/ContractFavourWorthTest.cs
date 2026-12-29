#nullable enable
using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>The everyday favours are worth what they cost, and their descriptions give the figures they're set to.</summary>
[TestFixture]
[TestOf(typeof(WGContractCallInPrototype))]
public sealed class ContractFavourWorthTest
{
    [Test]
    public async Task FavoursAreWorthTheirCost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            WGContractCallInPrototype CallIn(string id) => protos.Index<WGContractCallInPrototype>(id);
            WGContractCallInItem Item(string id, string item) => ((WGContractCallInGive) CallIn(id).Effect).Items.Single(i => i.Id == item);
            string Text(string id) => loc.GetString(CallIn(id).Description);

            Assert.Multiple(() =>
            {
                // Every shop chit is the same favour, whoever gives it.
                var chits = protos.EnumeratePrototypes<WGContractCallInPrototype>()
                    .Where(c => c.ID.StartsWith("WGCallIn") && c.Name == "wg-contract-callin-chit").ToList();
                Assert.That(chits, Has.Count.EqualTo(8));
                Assert.That(chits.Select(c => c.Standing), Is.All.EqualTo(50));
                var chit = new WGContractChitComponent();
                Assert.That(chit.MaxOff, Is.EqualTo(10000));
                Assert.That(Text("WGCallInPortChit"), Does.Contain(FormattableString.Invariant($"{chit.MaxOff:N0} thalers")));

                foreach (var id in new[] { "WGCallInPortAdvance", "WGCallInLabAdvance" })
                {
                    var amount = ((WGContractCallInPay) CallIn(id).Effect).Amount;
                    Assert.That(amount, Is.EqualTo(40000));
                    Assert.That(CallIn(id).Standing, Is.EqualTo(200));
                    Assert.That(Text(id), Does.Contain(FormattableString.Invariant($"{amount:N0} thalers")));
                }

                Assert.That(CallIn("WGCallInPortTowGear").Standing, Is.EqualTo(50));
                Assert.That(Item("WGCallInPortTowGear", "WGTetherInstaller").LoanMinutes, Is.Zero, "The tow gear's installer is taken back.");

                // The same cable and installer cost about 5,185 at a vending machine.
                Assert.That(CallIn("WGCallInPortTowKit").Thalers, Is.LessThan(5000));

                Assert.That(Item("WGCallInPortMaintenancePass", "WGContractMaintenancePass").LoanMinutes, Is.EqualTo(120f));
                Assert.That(Text("WGCallInPortMaintenancePass"), Does.Contain("2 hours"));

                var loaner = (WGContractCallInLoaner) CallIn("WGCallInPortLoaner").Effect;
                Assert.That(loaner.Minutes, Is.EqualTo(90f));
                Assert.That(Text("WGCallInPortLoaner"), Does.Contain("90 minutes"));
            });
        });

        await pair.CleanReturnAsync();
    }
}
