#nullable enable
using System.Reflection;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.ProfileSaves;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A bank change whose save fails leaves the balance alone, so trying again applies it once.</summary>
[TestFixture]
[TestOf(typeof(BankSystem))]
public sealed class BankSaveFailureTest
{
    private const int Start = 10000;

    [TestCase(500)]
    [TestCase(-500)]
    public async Task FailedSaveIsUndoneOnce(int change)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var bank = server.System<BankSystem>();
        var user = pair.Player!.UserId;

        HumanoidCharacterProfile Cached() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
        Task<bool> Change() => change > 0
            ? bank.TryBankDepositOffline(user, prefs.GetPreferences(user), Cached(), change)
            : bank.TryBankWithdrawOffline(user, prefs.GetPreferences(user), Cached(), -change);

        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0,
            HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(Start)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted);
        await save;

        // A database that has never heard of the player refuses the save.
        var field = typeof(ServerDbManager).GetField("_db", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var queue = (WGUserWriteQueue) typeof(ServerDbManager)
            .GetField("_wgProfileWrites", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(db)!;
        var real = field.GetValue(db);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var empty = new ServerDbSqlite(() => options,
            true,
            server.ResolveDependency<IConfigurationManager>(),
            true,
            server.ResolveDependency<ILogManager>().GetSawmill("db.ops"));

        Task<bool> failed = default!;
        Task edit = default!;
        var release = new TaskCompletionSource();
        try
        {
            await server.WaitAssertion(() =>
            {
                field.SetValue(db, empty);
                _ = queue.Run(user, () => release.Task);
                failed = Change();
                Assert.That(failed.IsCompleted, Is.False);
                Assert.That(Cached().BankBalance, Is.EqualTo(Start + change));

                // An edit made while the save is in flight must outlive the undo.
                edit = prefs.SetProfile(user, 0, Cached().WithAge(40));
                release.SetResult();
            });
            await PoolManager.WaitUntil(server, () => failed.IsCompleted && edit.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await server.WaitPost(() => field.SetValue(db, real));
        }

        Assert.That(failed.Exception, Is.Not.Null, "The failed save was reported as a payment made.");
        Assert.That(edit.Exception, Is.Not.Null);
        await server.WaitAssertion(() =>
        {
            Assert.That(Cached().BankBalance, Is.EqualTo(Start), "The failed change stayed in the cached profile.");
            Assert.That(Cached().Age, Is.EqualTo(40), "The undo threw away a later edit.");
        });

        Task<bool> retry = default!;
        await server.WaitPost(() => retry = Change());
        await PoolManager.WaitUntil(server, () => retry.IsCompleted);
        Assert.That(await retry, Is.True);
        await server.WaitAssertion(() => Assert.That(Cached().BankBalance, Is.EqualTo(Start + change)));

        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        Assert.That(stored.BankBalance, Is.EqualTo(Start + change));
        await pair.CleanReturnAsync();
    }
}
