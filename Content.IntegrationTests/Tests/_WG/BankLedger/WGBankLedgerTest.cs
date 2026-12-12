using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;

namespace Content.IntegrationTests.Tests._WG.BankLedger;

/// <summary>Bank changes reach the character's ledger in the database, labelled by what they were for (#1347).</summary>
[TestFixture]
[TestOf(typeof(WGBankLedgerSystem))]
public sealed class WGBankLedgerTest
{
    [Test]
    public async Task DepositsAndWithdrawalsAreRecorded()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        Task flush = Task.CompletedTask;

        await server.WaitPost(() =>
        {
            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            Assert.That(bank.TryBankDeposit(session, preferences, profile, 700, out _), "The deposit should go through.");

            preferences = prefs.GetPreferences(session.UserId);
            profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            using (ledger.Reason(WGBankLedgerKind.ShipPurchase, "Test Hull"))
                Assert.That(bank.TryBankWithdraw(session, preferences, profile, 200, out _), "The withdrawal should go through.");

            flush = ledger.FlushAsync();
        });
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, WGBankLedgerSystem.Shown);
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.GreaterThanOrEqualTo(2));
            var purchase = rows[0];
            Assert.That((WGBankLedgerKind) purchase.Kind, Is.EqualTo(WGBankLedgerKind.ShipPurchase));
            Assert.That(purchase.Amount, Is.EqualTo(-200));
            Assert.That(purchase.Note, Is.EqualTo("Test Hull"));

            var deposit = rows[1];
            Assert.That((WGBankLedgerKind) deposit.Kind, Is.EqualTo(WGBankLedgerKind.Deposit));
            Assert.That(deposit.Amount, Is.EqualTo(700));
            Assert.That(deposit.BalanceAfter - 200, Is.EqualTo(purchase.BalanceAfter), "Each row should carry the balance after it.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An offline change records after its database save; it keeps the label open when it started.</summary>
    [Test]
    public async Task OfflineChangeKeepsItsLabel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        Task<bool> deposit = Task.FromResult(false);

        await server.WaitPost(() =>
        {
            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            using (ledger.Reason(WGBankLedgerKind.Admin))
                deposit = bank.TryBankDepositOffline(session.UserId, preferences, profile, 300);
        });
        Assert.That(await deposit, "The offline deposit should go through.");

        Task flush = Task.CompletedTask;
        await server.WaitPost(() => flush = ledger.FlushAsync());
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, WGBankLedgerSystem.Shown);
        Assert.That(rows, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            Assert.That((WGBankLedgerKind) rows[0].Kind, Is.EqualTo(WGBankLedgerKind.Admin),
                "The label should survive the save the offline deposit awaits.");
            Assert.That(rows[0].Amount, Is.EqualTo(300));
        });

        await pair.CleanReturnAsync();
    }
}
