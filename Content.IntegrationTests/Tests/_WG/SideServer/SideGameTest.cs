#nullable enable
using System.Linq;
using System.Reflection;
using System.Threading;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.MonoCoins;
using Content.Server._NF.Bank;
using Content.Server._WG.SafetyDepositBox;
using Content.Server._WG.Savings;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.SideServer;

/// <summary>A running game as a side or main server, with another server on its database.</summary>
[TestFixture]
public sealed class SideGameTest
{
    private const int Start = 10000;

    /// <summary>The game's server given a role, as if it had started with it. Undone when disposed.</summary>
    private sealed class InRole : IAsyncDisposable
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly TestPair _pair;
        public readonly WGSideServerManager Manager;
        public readonly ServerDbBase Db;
        public WGSideIdentity Self = default!;
        public WGSideIdentity Other = default!;

        private InRole(TestPair pair)
        {
            _pair = pair;
            Manager = pair.Server.ResolveDependency<WGSideServerManager>();
            Db = (ServerDbBase) typeof(ServerDbManager).GetField("_db", Hidden)!.GetValue(pair.Server.ResolveDependency<IServerDbManager>())!;
        }

        public static async Task<InRole> Begin(TestPair pair, WGSideRole role, WGPurse purse = WGPurse.Bank)
        {
            var made = new InRole(pair);
            var user = pair.Player!.UserId;
            await made.Run(async () =>
            {
                made.Other = new WGSideIdentity(role == WGSideRole.Side ? WGSideRole.Main : WGSideRole.Side, (await made.Db.AddOrGetServer("other")).Item1.Id, Guid.NewGuid(), 600);
                made.Self = new WGSideIdentity(role, (await made.Db.AddOrGetServer("self")).Item1.Id, Guid.NewGuid(), 600) { Purse = purse };
                foreach (var identity in new[] { made.Other, made.Self })
                {
                    made.Db.WGSide = identity;
                    Assert.That(await made.Db.WGRegisterSide(), Is.True);
                }

                made.Set("_identity", made.Self);
                made.Set("_ready", true);
                typeof(WGSideServerManager).GetProperty(nameof(WGSideServerManager.Role))!.SetValue(made.Manager, role);
                await made.Manager.HoldForLoad(pair.Player!, CancellationToken.None);
                await pair.Server.ResolveDependency<IServerPreferencesManager>().RefreshPreferencesAsync(pair.Player!, CancellationToken.None);
            });
            Assert.That(await made.Db.WGBeatSide(), Has.Property(nameof(WGSideBeat.Held)).EquivalentTo(new[] { user.UserId }));
            return made;
        }

        /// <summary>Does something as the other server.</summary>
        public Task AsOther(Func<Task> action) => Run(async () =>
        {
            Db.WGSide = Other;
            try
            {
                await action();
            }
            finally
            {
                Db.WGSide = Self;
            }
        });

        public async Task Run(Func<Task> action)
        {
            Task task = default!;
            await _pair.Server.WaitPost(() => task = action());
            await PoolManager.WaitUntil(_pair.Server, () => task.IsCompleted);
            await task;
        }

        private void Set(string field, object? value) => typeof(WGSideServerManager).GetField(field, Hidden)!.SetValue(Manager, value);

        public async ValueTask DisposeAsync()
        {
            await Run(async () =>
            {
                Manager.PlayerLeft(_pair.Player!);
                foreach (var identity in new[] { Other, Self })
                {
                    Db.WGSide = identity;
                    await Db.WGLeaveSide();
                }

                Db.WGSide = null;
                Set("_identity", null);
                Set("_ready", false);
                typeof(WGSideServerManager).GetProperty(nameof(WGSideServerManager.Role))!.SetValue(Manager, WGSideRole.Off);
                await _pair.Server.ResolveDependency<IServerPreferencesManager>().RefreshPreferencesAsync(_pair.Player!, CancellationToken.None);
            });
        }
    }

    private static async Task<(TestPair Pair, EntityUid Body)> Player()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(pair.Player!.UserId, 0,
            HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName("Ada Lark").WithBankBalance(Start)));
        await PoolManager.WaitUntil(server, () => save.IsCompleted);
        await save;
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            server.EntMan.EnsureComponent<BankAccountComponent>(body);
        });
        return (pair, body);
    }

    private static HumanoidCharacterProfile Cached(TestPair pair) =>
        (HumanoidCharacterProfile) pair.Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(pair.Player!.UserId).Characters[0];

    [TestCase(WGPurse.Bank, Start - 300 + 50)]
    [TestCase(WGPurse.Wallet, 75000 - 300 + 50)]
    [TestCase(WGPurse.None, WGPurseRules.Plenty)]
    public async Task ShopsAndPaymentsUseTheMoneyOfTheRound(WGPurse purse, int after)
    {
        var (pair, body) = await Player();
        await using (var role = await InRole.Begin(pair, WGSideRole.Side, purse))
        {
            var bank = pair.Server.System<BankSystem>();
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(bank.TryBankWithdraw(body, 300), Is.True);
                Assert.That(bank.TryBankDeposit(body, 50), Is.True);
                Assert.That(bank.TryGetBalance(body, out var balance), Is.True);
                Assert.That(balance, Is.EqualTo(after));
                if (purse == WGPurse.None)
                    Assert.That(bank.TryBankWithdraw(body, int.MaxValue), Is.True, "Everything is free.");
            });
            await role.Run(() => pair.Server.ResolveDependency<IServerDbManager>().WaitForProfileSaves(pair.Player!.UserId));
            role.Self.Purse = WGPurse.Bank;
            await role.Run(async () => Assert.That((await SideDatabase.Load(role.Db, pair.Player!.UserId)).BankBalance,
                Is.EqualTo(purse == WGPurse.Bank ? after : Start), "Only shared money reaches the bank."));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WhatCantBeSavedIsRefusedBeforeItCosts()
    {
        var (pair, body) = await Player();
        var server = pair.Server;
        await using (var role = await InRole.Begin(pair, WGSideRole.Side))
        {
            var prefs = server.ResolveDependency<IServerPreferencesManager>();
            await server.WaitPost(() =>
            {
                server.System<SafetyDepositBoxSystem>().RemotePurchase(body, "SafetyDepositBoxSmall");
                server.System<WGSavingsSystem>().RemoteTransfer(body, 100, true);
                server.System<WGSavingsSystem>().PayRoundInterest();
            });
            await pair.RunTicksSync(10);
            Assert.That(Cached(pair).BankBalance, Is.EqualTo(Start));
            await role.Run(async () => Assert.That(await role.Db.GetPlayerSafetyDepositBoxes(pair.Player!.UserId.UserId, 0), Is.Empty));
            await role.Run(async () => Assert.That(await role.Db.GetMonoCoinsAsync(pair.Player!.UserId), Is.Zero));

            // A sale would pay each time, as the module is still there after the next load.
            var module = server.ProtoMan.EnumeratePrototypes<WGCyborgModulePrototype>().First(m => m.Price > 0).ID;
            await role.Run(() => prefs.SetProfile(pair.Player!.UserId, 0, Cached(pair).WithCyborgModules([module], [])));
            await role.Run(() => prefs.SetProfile(pair.Player!.UserId, 0, Cached(pair).WithCyborgModuleDraft([], [], [module]), false));
            Assert.That(Cached(pair).BankBalance, Is.EqualTo(Start));
            Assert.That(Cached(pair).CyborgModules, Has.Count.EqualTo(1));

            // A client's own idea of its name, purse, balance and unlocks.
            await role.Run(() => prefs.SetProfile(pair.Player!.UserId, 0,
                new HumanoidCharacterProfile(Cached(pair)).WithName("Other Name").WithFlavorText("New").WithPurse(WGPurse.None, 5), false));
            Assert.Multiple(() =>
            {
                Assert.That(Cached(pair).Name, Is.EqualTo("Ada Lark"), "Standing is kept by name.");
                Assert.That(Cached(pair).FlavorText, Is.EqualTo("New"));
                Assert.That((Cached(pair).Purse, Cached(pair).BankBalance), Is.EqualTo((WGPurse.Bank, Start)));
            });
            Assert.ThrowsAsync<WGSideRefusedException>(() => server.ResolveDependency<MonoCoinsManager>().AddMonoCoinsAsync(pair.Player!.UserId, 5));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The balance of the last round's money can't be spent before the new one is read.</summary>
    [Test]
    public async Task OldMoneyIsNoGoodAfterAChange()
    {
        var (pair, body) = await Player();
        await using (var role = await InRole.Begin(pair, WGSideRole.Side, WGPurse.None))
        {
            var bank = pair.Server.System<BankSystem>();
            var prefs = pair.Server.ResolveDependency<IServerPreferencesManager>();
            await pair.Server.WaitAssertion(() =>
            {
                role.Self.Purse = WGPurse.Bank;
                Assert.That(bank.TryBankWithdraw(body, 5000), Is.False);
                Assert.That(bank.TryBankDeposit(body, 5000), Is.False);
            });
            await role.Run(async () =>
            {
                var refresh = prefs.RefreshPreferencesAsync(pair.Player!, CancellationToken.None);
                await Task.WhenAll(refresh, prefs.SetProfile(pair.Player!.UserId, 0, Cached(pair).WithAge(44)));
            });
            Assert.That((Cached(pair).Purse, Cached(pair).BankBalance), Is.EqualTo((WGPurse.Bank, Start)));
            await pair.Server.WaitAssertion(() => Assert.That(bank.TryBankWithdraw(body, 5000), Is.True));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MailReachesAPlayerWhoIsHere()
    {
        var (pair, body) = await Player();
        var server = pair.Server;
        var user = pair.Player!.UserId;
        await using (var role = await InRole.Begin(pair, WGSideRole.Side))
        {
            var bank = server.System<BankSystem>();
            await role.AsOther(async () => Assert.That(await role.Db.WGSendMail(user, 0, "Ada Lark", 700, 0, "Wage"), Is.True));
            // Spent a moment before, and still being saved.
            await role.Run(async () =>
            {
                Assert.That(bank.TryBankWithdraw(body, 100), Is.True);
                await Task.WhenAll(bank.PaySideMail(user), bank.PaySideMail(user));
            });
            await server.WaitAssertion(() =>
            {
                Assert.That(Cached(pair).BankBalance, Is.EqualTo(Start + 600));
                Assert.That(server.EntMan.GetComponent<BankAccountComponent>(body).Balance, Is.EqualTo(Start + 600));
                Assert.That(bank.TryBankWithdraw(body, 1), Is.True);
            });
            await role.Run(() => server.ResolveDependency<IServerDbManager>().WaitForProfileSaves(user));
            await role.Run(async () => Assert.That((await SideDatabase.Load(role.Db, user)).BankBalance, Is.EqualTo(Start + 599)));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MoneyForSomebodyOnTheOtherServerIsSentAndNoneIsTaken()
    {
        var (pair, _) = await Player();
        var server = pair.Server;
        await using (var role = await InRole.Begin(pair, WGSideRole.Main))
        {
            var bank = server.System<BankSystem>();
            var away = new NetUserId(Guid.NewGuid());
            var profile = new HumanoidCharacterProfile { Name = "Bo Reed" }.WithBankBalance(Start);
            PlayerPreferences prefs = default!;
            await role.Run(async () =>
            {
                await role.Db.InitPrefsAsync(away, profile);
                prefs = (await role.Db.GetPlayerPreferencesAsync(away))!;
            });
            var character = (HumanoidCharacterProfile) prefs.Characters[0];

            // Nowhere: changed at once, and the account is let go again.
            await role.Run(async () => Assert.That(await bank.TryBankWithdrawOffline(away, prefs, character, 1000), Is.True));
            await role.AsOther(async () =>
            {
                for (var i = 0; i < 50 && !(await role.Db.WGClaimAccount(away)).Held; i++)
                    await Task.Delay(20);
                Assert.That((await role.Db.WGClaimAccount(away)).Held, Is.True);
            });

            await role.Run(async () => Assert.That(await bank.TryBankWithdrawOffline(away, prefs, character, 5), Is.False));
            await role.Run(async () => Assert.That(await bank.TryBankDepositOffline(away, prefs, character, 250), Is.True));
            await role.Run(async () => Assert.That(await server.ResolveDependency<IServerPreferencesManager>().EditProfile(away, 0, p => p.WithAge(77)), Is.False));
            await role.Run(async () => Assert.That((await SideDatabase.Load(role.Db, away)).BankBalance, Is.EqualTo(Start - 1000), "It waits."));
            await role.AsOther(async () => Assert.That((await role.Db.WGPayMail(away)).Single().Balance, Is.EqualTo(Start - 750)));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Money a signed contract counts on can't be spent on the other server before the crew is paid.</summary>
    [Test]
    public async Task ASignedContractKeepsTheAccountHere()
    {
        var (pair, _) = await Player();
        var user = pair.Player!.UserId;
        await using (var role = await InRole.Begin(pair, WGSideRole.Main))
        {
            var bank = pair.Server.System<BankSystem>();
            await pair.Server.WaitPost(() =>
            {
                bank.ChangeViperHold(user, 0, 500);
                role.Manager.PlayerLeft(pair.Player!);
            });
            await role.AsOther(async () => Assert.That((await role.Db.WGClaimAccount(user)).Held, Is.False));
            await pair.Server.WaitPost(() => bank.ChangeViperHold(user, 0, -500));
            var held = true;
            for (var i = 0; i < 100 && held; i++)
            {
                await Task.Delay(100);
                await pair.RunTicksSync(1);
                await role.Run(async () => held = (await role.Db.WGBeatSide()).Held.Contains(user.UserId));
            }

            Assert.That(held, Is.False);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A player leaves while something of theirs is changed: neither waits for the other forever.</summary>
    [Test]
    public async Task LeavingDuringAnEditLetsBothFinish()
    {
        var (pair, _) = await Player();
        var server = pair.Server;
        var user = pair.Player!.UserId;
        await using (var role = await InRole.Begin(pair, WGSideRole.Main))
        {
            var prefs = server.ResolveDependency<IServerPreferencesManager>();
            for (var i = 0; i < 5; i++)
            {
                await role.Run(async () =>
                {
                    var save = prefs.SetProfile(user, 0, Cached(pair).WithAge(30 + i));
                    role.Manager.PlayerLeft(pair.Player!);
                    var edit = prefs.EditProfile(user, 0, p => p.WithBankBalance(p.BankBalance + 1), 1);
                    var back = role.Manager.HoldForLoad(pair.Player!, CancellationToken.None);
                    await Task.WhenAll(save, edit, back);
                    Assert.That(await edit, Is.True);
                });
            }

            Assert.That(Cached(pair).BankBalance, Is.EqualTo(Start + 5));
            await role.Run(async () => Assert.That((await SideDatabase.Load(role.Db, user)).BankBalance, Is.EqualTo(Start + 5)));
            Assert.That((await role.Db.WGBeatSide()).Held, Does.Contain(user.UserId));
        }

        await pair.CleanReturnAsync();
    }
}
