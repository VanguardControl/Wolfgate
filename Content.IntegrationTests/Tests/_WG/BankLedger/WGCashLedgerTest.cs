using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Drydock;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Drydock;
using Content.Shared.Preferences;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.BankLedger;

/// <summary>Cash printed for hulls and Scions shows under its own name, without touching anybody's bank balance.</summary>
[TestFixture]
[TestOf(typeof(WGBankLedgerSystem))]
public sealed class WGCashLedgerTest
{
    /// <summary>A sale paid in cash leaves a row with the amount 0 and the sum in its note, and a line in the round dump.</summary>
    [Test]
    public async Task CashIsNotedButNotBanked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ledger = server.System<WGBankLedgerSystem>();
        var dump = server.System<WGEconomyDumpSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var files = server.ResolveDependency<IResourceManager>().UserData;
        var user = pair.Player!.UserId;
        var slot = 0;
        var balance = 0;
        var before = 0L;
        Task flush = Task.CompletedTask;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGEconomyCVars.DumpEnabled, true);
            var preferences = prefs.GetPreferences(user);
            slot = preferences.SelectedCharacterIndex;
            balance = ((HumanoidCharacterProfile) preferences.SelectedCharacter).BankBalance;
            before = dump.Report().MoneyIn;
            ledger.RecordCash(user, slot, WGBankLedgerKind.ChopShop, 500_000, "Test Wyvern");
            ledger.RecordCash(user, slot, WGBankLedgerKind.ChopShop, 250_000, "Test Nebula");
            // Nobody behind the sale: it is still counted.
            ledger.RecordCash(null, null, WGBankLedgerKind.Scion, 2_500_000, "Test Scion");
            dump.Flush();
            flush = ledger.FlushAsync();
        });
        await flush;

        var rows = await db.GetBankLedgerAsync(user.UserId, slot, 2);
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That((WGBankLedgerKind) rows[0].Kind, Is.EqualTo(WGBankLedgerKind.ChopShop));
            Assert.That(rows.Select(row => row.Amount), Has.All.Zero, "The cash isn't in the bank, so the row must move nothing.");
            Assert.That(rows.Select(row => row.BalanceAfter), Has.All.EqualTo(balance));
            Assert.That(rows[1].Note, Does.StartWith("500,000 ").And.Contain("Test Wyvern"));
        });

        await server.WaitAssertion(() =>
        {
            var report = dump.Report();
            var chop = report.CashByKind.Single(kind => kind.Kind == nameof(WGBankLedgerKind.ChopShop));
            Assert.Multiple(() =>
            {
                Assert.That(((HumanoidCharacterProfile) prefs.GetPreferences(user).SelectedCharacter).BankBalance, Is.EqualTo(balance));
                Assert.That(report.MoneyIn, Is.EqualTo(before), "Printed cash was counted as bank income too.");
                Assert.That(chop.In, Is.EqualTo(750_000));
                Assert.That(chop.Count, Is.EqualTo(2));
            });

            var lines = files.ReadAllText(WGEconomyDumpSystem.RoundFolder(report.Round) / "cash.jsonl")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonDocument.Parse(line).RootElement)
                .ToList();
            Assert.That(lines.Sum(line => line.GetProperty("amount").GetInt64()), Is.EqualTo(3_250_000));
            Assert.That(lines[0].GetProperty("username").GetString(), Is.Empty, "The dump named somebody with names off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The kinds the panel and stored rows know by number keep their numbers.</summary>
    [Test]
    public void KindsKeepTheirNumbers()
    {
        Assert.Multiple(() =>
        {
            Assert.That((int) WGBankLedgerKind.Cash, Is.EqualTo(11));
            Assert.That((int) WGBankLedgerKind.Admin, Is.EqualTo(19));
            Assert.That((int) WGBankLedgerKind.ChopShop, Is.EqualTo(20));
            Assert.That((int) WGBankLedgerKind.Scion, Is.EqualTo(21));
        });
    }

    /// <summary>The books hold exactly what a chop shop printed, also for a break whose console is destroyed half way.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ChopShopPayIsBookedAsPrinted(bool destroyed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var dump = server.System<WGEconomyDumpSystem>();

        EntityUid console = default, crane = default, ship = default, actor = default, yard = default;
        var before = 0L;
        var entries = 0;
        await server.WaitAssertion(() =>
        {
            (console, crane, ship) = ChopShopTest.SetUpChopShop(pair, map.MapId);
            yard = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            em.AddComponent<VesselComponent>(ship).VesselId = "Guppy";
            actor = em.Spawn("MobHuman", new MapCoordinates(0, 0, map.MapId));
            before = Booked(dump);
            entries = Entries(dump);
        });

        await MobileDrydockTest.WaitForCranePower(pair, crane);
        await server.WaitAssertion(() =>
            Assert.That(drydock.TryStartBreak(console, em.GetComponent<WGDrydockConsoleComponent>(console), ship, actor), Is.True));

        if (destroyed)
        {
            await DrydockTest.RunUntil(pair, 400, 5, () =>
                !em.TryGetComponent(console, out WGDrydockJobComponent job) || job.Done >= 8);
            await server.WaitPost(() => em.DeleteEntity(console));
        }

        await DrydockTest.RunUntil(pair, 400, 30, () => !em.HasComponent<WGDrydockJobComponent>(console));
        await server.WaitAssertion(() =>
        {
            var printed = ChopShopTest.ThalersOn(pair, yard, out _);
            Assert.That(printed, Is.GreaterThan(0));
            Assert.That(Booked(dump) - before, Is.EqualTo(printed));
            Assert.That(Entries(dump) - entries, Is.EqualTo(1), "A break left more than one entry.");
        });

        await pair.CleanReturnAsync();
    }

    private static int Entries(WGEconomyDumpSystem dump)
    {
        return dump.Report().CashByKind.SingleOrDefault(kind => kind.Kind == nameof(WGBankLedgerKind.ChopShop))?.Count ?? 0;
    }

    private static long Booked(WGEconomyDumpSystem dump)
    {
        return dump.Report().CashByKind.SingleOrDefault(kind => kind.Kind == nameof(WGBankLedgerKind.ChopShop))?.In ?? 0;
    }
}
