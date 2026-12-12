using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;

namespace Content.IntegrationTests.Tests._WG.BankLedger;

/// <summary>The staff side of the bank ledger (#1347): the staff view, the round dump, the fast-income alert and the commands.</summary>
[TestFixture]
[TestOf(typeof(WGEconomyDumpSystem))]
public sealed class WGEconomyToolsTest
{
    [Test]
    public async Task StaffViewDumpAndAlert()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var dump = server.System<WGEconomyDumpSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var resources = server.ResolveDependency<IResourceManager>();
        var session = pair.Player!;
        var slot = 0;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGEconomyCVars.DumpEnabled, true);
            cfg.SetCVar(WGEconomyCVars.AlertAmount, 1000);
            cfg.SetCVar(WGEconomyCVars.AlertMinutes, 10);

            for (var i = 0; i < 3; i++)
            {
                var preferences = prefs.GetPreferences(session.UserId);
                slot = preferences.SelectedCharacterIndex;
                var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
                using (ledger.Reason(WGBankLedgerKind.Reward, "Test Bounty"))
                    Assert.That(bank.TryBankDeposit(session, preferences, profile, 600, out _), "The deposit should go through.");
            }

            dump.Flush();
        });

        // The alert fires once, on the second deposit, and not again within its window.
        var report = dump.Report();
        Assert.Multiple(() =>
        {
            Assert.That(report.Alerts, Has.Count.EqualTo(1), "Crossing the alert amount should alert staff once per window.");
            Assert.That(report.Alerts[0].Total, Is.EqualTo(1200));
            Assert.That(report.ByKind.Single(k => k.Kind == nameof(WGBankLedgerKind.Reward)).In, Is.EqualTo(1800));
            Assert.That(report.MoneyIn, Is.GreaterThanOrEqualTo(1800));
        });

        // Every change is a parseable JSON line with its label, note, amount and character.
        var lines = resources.UserData.ReadAllText(WGEconomyDumpSystem.RoundFolder(report.Round) / "bank.jsonl")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .Where(line => line.GetProperty("kind").GetString() == nameof(WGBankLedgerKind.Reward))
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Count.EqualTo(3));
            Assert.That(lines[0].GetProperty("amount").GetInt64(), Is.EqualTo(600));
            Assert.That(lines[0].GetProperty("note").GetString(), Is.EqualTo("Test Bounty"));
            Assert.That(lines[0].GetProperty("user_id").GetGuid(), Is.EqualTo(session.UserId.UserId));
            Assert.That(lines[0].GetProperty("slot").GetInt32(), Is.EqualTo(slot));
            Assert.That(resources.UserData.Exists(WGEconomyDumpSystem.RoundFolder(report.Round) / "meta.json"));
            Assert.That(resources.UserData.Exists(WGEconomyDumpSystem.Folder / "SCHEMA.md"));
        });

        // Staff see every stored row of the character.
        Task<WGBankLedgerAdminEvent?> view = null!;
        await server.WaitPost(() => view = ledger.AdminView(session.UserId, null));
        await PoolManager.WaitUntil(server, () => view.IsCompleted);
        var result = await view;
        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Slot, Is.EqualTo(slot));
            Assert.That(result.Personal.Count(row => row.Kind == WGBankLedgerKind.Reward), Is.EqualTo(3));
            Assert.That(result.Characters.Any(c => c.Slot == slot));
        });

        // The commands run from the server console.
        await server.WaitPost(() =>
        {
            server.ConsoleHost.ExecuteCommand("economyreport");
            server.ConsoleHost.ExecuteCommand($"bankledger {session.UserId} 5");
        });
        await server.WaitRunTicks(5);

        await pair.CleanReturnAsync();
    }
}
