#nullable enable
using System.Collections.Generic;
using System.Reflection;
using Content.Client._NF.Bank.UI;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.MonoCoins;
using Content.Server._NF.Bank;
using Content.Server._NF.GameRule;
using Content.Server._WG.Savings;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Savings;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Savings;

/// <summary>
/// An ATM moves money between the bank and savings within what each holds, and round-end interest goes only to an
/// account that played long enough and is still alive.
/// </summary>
[TestFixture]
[TestOf(typeof(WGSavingsSystem))]
public sealed class WGSavingsTest
{
    [TestCase(1_000_000, 0, 400_000, true, 600_000, 400_000, TestName = "BankMovesIntoSavings")]
    [TestCase(0, 1_000_000, 250_000, false, 250_000, 750_000, TestName = "SavingsMoveIntoTheBank")]
    [TestCase(100, 0, 500, true, 100, 0, TestName = "TheBankCantMoveMoreThanItHolds")]
    [TestCase(0, 100, 500, false, 0, 100, TestName = "SavingsCantMoveMoreThanTheyHold")]
    [TestCase(1_000_000, 9_900_000, 100_001, true, 1_000_000, 9_900_000, TestName = "SavingsCantPassTheirMax")]
    [TestCase(1_000_000, 9_900_000, 100_000, true, 900_000, 10_000_000, TestName = "SavingsFillUpToTheirMax")]
    [TestCase(1_000_000, 10_000_000, 1, true, 1_000_000, 10_000_000, TestName = "FullSavingsTakeNothing")]
    [TestCase(1_000_000, 15_000_000, 1, true, 1_000_000, 15_000_000, TestName = "SavingsOverTheirMaxTakeNothing")]
    [TestCase(0, 15_000_000, 15_000_000, false, 15_000_000, 0, TestName = "SavingsOverTheirMaxCanAllBeTakenOut")]
    [TestCase(1_000_000, 10_000_000, 1, true, 1_000_000, 10_000_000, 2_000_000, TestName = "BlackwireHoldCannotMakeRoomForDeposits")]
    [TestCase(0, 1_000_000, 820_001, false, 0, 1_000_000, 180_000, TestName = "BlackwireHoldCannotBeWithdrawn")]
    [TestCase(0, 1_000_000, 820_000, false, 820_000, 180_000, 180_000, TestName = "UnreservedSavingsCanBeWithdrawn")]
    public async Task Transfer(int bank, long savings, int amount, bool toSavings, int bankAfter, long savingsAfter, int hold = 0)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, bank, savings);
        var server = pair.Server;
        var entMan = server.EntMan;

        var coins = server.ResolveDependency<MonoCoinsManager>();
        var atm = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            // The round-end summary notes the bank a character spawned with.
            var handler = typeof(NFAdventureRuleSystem).GetMethod("OnPlayerSpawningEvent", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies().WithBankBalance(bank);
            handler.Invoke(entMan.System<NFAdventureRuleSystem>(), new object[]
            {
                new PlayerSpawnCompleteEvent(bench.Body, pair.Player!, null, false, true, 0, EntityUid.Invalid, profile),
            });

            if (hold > 0)
                Assert.That(coins.ReserveSavings(bench.User, hold), Is.True);

            atm = entMan.SpawnAttachedTo("ComputerBankATM", bench.Coords);
            var message = new WGSavingsTransferMessage(amount, toSavings) { Actor = bench.Body, UiKey = BankATMMenuUiKey.ATM };
            entMan.EventBus.RaiseLocalEvent(atm, message);
        });

        // The transfer waits on the savings balance, so give it time to land.
        for (var i = 0; i < 50 && (bench.Bank() != bankAfter || bench.Savings() != savingsAfter - hold); i++)
        {
            await pair.RunTicksSync(1);
        }

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            if (hold > 0)
            {
                Assert.That(bench.Savings(), Is.EqualTo(savingsAfter - hold));
                coins.ReleaseSavings(bench.User, paid: false);
            }

            Assert.Multiple(() =>
            {
                Assert.That(bench.Bank(), Is.EqualTo(bankAfter), "The bank holds the wrong amount.");
                Assert.That(entMan.GetComponent<BankAccountComponent>(bench.Body).Balance, Is.EqualTo(bankAfter),
                    "The bank component shows the wrong balance.");
                Assert.That(bench.Savings(), Is.EqualTo(savingsAfter), "Savings hold the wrong amount.");
                Assert.That(entMan.System<WGSavingsSystem>().NetMoved(bench.Body), Is.EqualTo(bank - bankAfter),
                    "The wrong amount was noted as moved.");
                var name = entMan.GetComponent<MetaDataComponent>(bench.Body).EntityName;
                Assert.That(entMan.System<NFAdventureRuleSystem>().GetBankDataInfo(bench.User, name)?.Profit, Is.Zero,
                    "The round-end summary counts the move as profit or loss.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(100_000, 25_001, 0, 100_000, TestName = "StartingMoneyStaysInTheBank")]
    [TestCase(100_000, 25_000, 0, 75_000, TestName = "MoneyAboveTheStartingBalanceMoves")]
    [TestCase(75_000, 75_000, WGStartingMoney.Minutes, 0, TestName = "APlayedCharacterMovesItsStartingMoney")]
    public async Task NewCharacter(int bank, int amount, int minutesPlayed, int bankAfter)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, bank, 0);
        var server = pair.Server;
        var savingsSys = server.EntMan.System<WGSavingsSystem>();

        var marked = Task.CompletedTask;
        await server.WaitPost(() => marked = bench.SetFlags(WGStartingMoney.Mark()));
        await marked;

        await server.WaitPost(() =>
        {
            // Minutes as a dead body don't count.
            var mobs = server.EntMan.System<MobStateSystem>();
            mobs.ChangeMobState(bench.Body, MobState.Dead);
            for (var i = 0; i < WGStartingMoney.Minutes; i++)
            {
                savingsSys.CountMinute();
            }

            Assert.That(WGStartingMoney.Left(bench.Profile()), Is.EqualTo(WGStartingMoney.Minutes), "Time as a dead body was counted.");
            mobs.ChangeMobState(bench.Body, MobState.Alive);

            for (var i = 0; i < minutesPlayed; i++)
            {
                savingsSys.CountMinute();
            }

            savingsSys.RemoteTransfer(bench.Body, amount, true);
        });

        for (var i = 0; i < 50 && bench.Bank() != bankAfter; i++)
        {
            await pair.RunTicksSync(1);
        }

        await pair.RunTicksSync(5);
        Assert.Multiple(() =>
        {
            Assert.That(bench.Bank(), Is.EqualTo(bankAfter), "The bank holds the wrong amount.");
            Assert.That(bench.Savings(), Is.EqualTo(bank - bankAfter), "Savings hold the wrong amount.");
        });

        await server.WaitPost(() => marked = bench.SetFlags());
        await marked;
        await pair.CleanReturnAsync();
    }

    /// <summary>The deposit tax sends its share to savings only as far as they have room, and no thaler is lost.</summary>
    [TestCase(0, 550_510, TestName = "TheDepositTaxFillsEmptySavings")]
    [TestCase(9_900_000, 100_000, TestName = "TheDepositTaxStopsAtTheMax")]
    [TestCase(10_000_000, 0, TestName = "TheDepositTaxLeavesFullSavingsAlone")]
    [TestCase(15_000_000, 0, TestName = "TheDepositTaxLeavesSavingsOverTheMaxAlone")]
    public async Task DepositTax(long savings, int share)
    {
        const int bank = 2_000_000;
        const int deposit = 1_000_000;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, bank, savings);
        var server = pair.Server;

        // The pair puts the cvars back itself. With these, the tax sends about 550,000 of the deposit to savings.
        var deposited = false;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(MonoCVars.DepositThreshold, 1_000_000f);
            server.CfgMan.SetCVar(MonoCVars.DepositHighExp, 1f);
            deposited = server.EntMan.System<BankSystem>().TryBankDeposit(bench.Body, deposit);
        });
        await pair.RunTicksSync(5);

        Assert.That(deposited, "The deposit was refused.");
        Assert.Multiple(() =>
        {
            Assert.That(bench.Savings(), Is.EqualTo(savings + share), "Savings took the wrong share.");
            Assert.That(bench.Bank(), Is.EqualTo(bank + deposit - share), "Money was lost or made.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ATM is told of money on hold, which takes up room in savings, so its preview matches the deposit.</summary>
    [Test]
    public async Task TheAtmCountsMoneyOnHold()
    {
        const int hold = 2_000_000;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, 0, 9_000_000);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var coins = server.ResolveDependency<MonoCoinsManager>();
            Assert.That(coins.ReserveSavings(bench.User, hold), Is.True);
            var atm = entMan.SpawnAttachedTo("ComputerBankATM", bench.Coords);
            entMan.System<BankSystem>().UpdateAtmUi(atm, entMan.GetComponent<BankATMComponent>(atm), bench.Body, BankATMMenuUiKey.ATM);
            Assert.That(entMan.System<SharedUserInterfaceSystem>().TryGetUiState<BankATMMenuInterfaceState>(atm, BankATMMenuUiKey.ATM, out var state), Is.True);
            Assert.That(state!.Savings, Is.EqualTo(7_000_000), "Only what can be spent should be shown.");
            Assert.That(state.WGSavingsHeld, Is.EqualTo(hold));
            coins.ReleaseSavings(bench.User, paid: false);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ATM's window says why a transfer was refused, grows to fit it, and is as before once one goes through.</summary>
    [Test]
    public async Task TheAtmExplainsARefusal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var menu = new BankATMMenu();
            var size = menu.MinSize;
            menu.SetSavingsRefusal("Too much");
            menu.SetSavingsRefusal("Still too much");
            Assert.That(menu.SavingsRefusal.Visible, Is.True);
            Assert.That(menu.SavingsRefusal.GetMessage(), Is.EqualTo("Still too much"));
            Assert.That(menu.MinSize.Y, Is.GreaterThan(size.Y));

            menu.SetSavingsRefusal(null);
            Assert.That(menu.SavingsRefusal.Visible, Is.False);
            Assert.That(menu.MinSize, Is.EqualTo(size));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player can't send savings to somebody whose savings have no room, and isn't charged for trying.</summary>
    [TestCase(9_900_000, 100_000, true, TestName = "ATransferThatFitsGoesThrough")]
    [TestCase(9_900_000, 100_001, false, TestName = "ATransferThatDoesNotFitIsRefused")]
    [TestCase(15_000_000, 1, false, TestName = "ATransferToSavingsOverTheMaxIsRefused")]
    public async Task PlayerTransfer(long targetSavings, int amount, bool fits)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, 0, 1_000_000);
        var server = pair.Server;
        var coins = server.ResolveDependency<MonoCoinsManager>();
        var target = await server.AddDummySession();
        await PoolManager.WaitUntil(server, () => server.ResolveDependency<IServerPreferencesManager>().HavePreferencesLoaded(target));

        var set = Task.CompletedTask;
        await server.WaitPost(() => set = coins.SetMonoCoinsBalanceAsync(target.UserId, targetSavings));
        await set;

        // Run on a shell of its own, since the test console fails a test on any command error, a wanted refusal too.
        var shell = new RecordingShell(server.ConsoleHost, pair.Player!);
        await server.WaitPost(() => server.ConsoleHost.AvailableCommands["currency:transfer"]
            .Execute(shell, $"{target.Name} {amount}", new[] { target.Name, amount.ToString() }));

        for (var i = 0; i < 50 && fits && (coins.GetMonoCoinsBalance(target.UserId) ?? 0) == targetSavings; i++)
        {
            await pair.RunTicksSync(1);
        }

        await pair.RunTicksSync(5);
        var sent = fits ? amount : 0;
        var refusal = string.Empty;
        await server.WaitPost(() => refusal = Loc.GetString("wg-savings-transfer-no-room", ("player", target.Name),
            ("room", BankSystemExtensions.ToSpesoString(Math.Max(0, 10_000_000 - targetSavings)))));
        Assert.Multiple(() =>
        {
            Assert.That(shell.Errors, Is.EqualTo(fits ? Array.Empty<string>() : new[] { refusal }), "The sender was told the wrong thing.");
            Assert.That(bench.Savings(), Is.EqualTo(1_000_000 - sent), "The sender was charged the wrong amount.");
            Assert.That(coins.GetMonoCoinsBalance(target.UserId), Is.EqualTo(targetSavings + sent), "The target got the wrong amount.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Money on its way keeps its room in the target's savings, so a second transfer can't take it as well. The room is
    /// free again once it is released, and after a transfer that went through.
    /// </summary>
    [Test]
    public async Task ATransferCannotTakeRoomKeptForAnother()
    {
        const long max = 10_000_000, had = 1_000_000;
        const int amount = 100_000;

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, 0, had);
        var server = pair.Server;
        var coins = server.ResolveDependency<MonoCoinsManager>();
        var target = await server.AddDummySession();
        await PoolManager.WaitUntil(server, () => server.ResolveDependency<IServerPreferencesManager>().HavePreferencesLoaded(target));

        var set = Task.CompletedTask;
        await server.WaitPost(() => set = coins.SetMonoCoinsBalanceAsync(target.UserId, max - amount));
        await set;

        // The test database answers at once, so the first transfer is stood in for by the room it keeps while it waits.
        var kept = Task.FromResult<long?>(0);
        await server.WaitPost(() => kept = coins.ReserveSavingsAsync(target.UserId, amount));
        Assert.That(await kept, Is.Null, "The room should be there to keep.");

        var shell = new RecordingShell(server.ConsoleHost, pair.Player!);
        async Task Send()
        {
            await server.WaitPost(() => server.ConsoleHost.AvailableCommands["currency:transfer"]
                .Execute(shell, $"{target.Name} {amount}", new[] { target.Name, amount.ToString() }));
            await pair.RunTicksSync(5);
        }

        await Send();
        Assert.Multiple(() =>
        {
            Assert.That(shell.Errors, Has.Count.EqualTo(1), "The room is taken, so the transfer should be refused.");
            Assert.That(bench.Savings(), Is.EqualTo(had), "A refused transfer shouldn't cost the sender anything.");
            Assert.That(coins.GetMonoCoinsBalance(target.UserId), Is.EqualTo(max - amount));
        });

        await server.WaitPost(() => coins.ReleaseSavings(target.UserId, amount));
        await Send();
        await PoolManager.WaitUntil(server, () => coins.GetMonoCoinsBalance(target.UserId) == max);
        Assert.Multiple(() =>
        {
            Assert.That(shell.Errors, Has.Count.EqualTo(1), "With the room released the transfer should go through.");
            Assert.That(bench.Savings(), Is.EqualTo(had - amount));
            Assert.That(coins.SavingsSetAside(target.UserId), Is.Zero, "A finished transfer should keep no room.");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(60, false, 1_000_000, 40_000, TestName = "ASurvivorEarnsInterest")]
    [TestCase(60, false, 5_000_000, 120_000, TestName = "ASurvivorEarnsBothSteps")]
    [TestCase(60, false, 9_900_000, 100_000, TestName = "InterestFillsSavingsToTheirMax")]
    [TestCase(60, false, 10_000_000, 0, TestName = "FullSavingsEarnNothing")]
    [TestCase(60, false, 15_000_000, 0, TestName = "SavingsOverTheirMaxStayUntouched")]
    [TestCase(5, false, 1_000_000, 0, TestName = "ALateJoinerEarnsNone")]
    [TestCase(60, true, 1_000_000, 0, TestName = "TheDeadEarnNone")]
    public async Task Interest(int minutesPlayed, bool dead, long savings, long earned)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var bench = await Bench.Create(pair, 0, savings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var expected = savings + earned;

        await server.WaitPost(() =>
        {
            if (dead)
                entMan.System<MobStateSystem>().ChangeMobState(bench.Body, MobState.Dead);

            var savingsSys = entMan.System<WGSavingsSystem>();
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            savingsSys.RecordSpawn(bench.User, now - TimeSpan.FromMinutes(minutesPlayed));
            savingsSys.PayRoundInterest();
        });

        for (var i = 0; i < 50 && bench.Savings() != expected; i++)
        {
            await pair.RunTicksSync(1);
        }

        await pair.RunTicksSync(5);
        Assert.That(bench.Savings(), Is.EqualTo(expected), "The wrong interest was paid.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's server shell that keeps the errors it is given.</summary>
    private sealed class RecordingShell(IConsoleHost host, ICommonSession player) : IConsoleShell
    {
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => false;
        public bool IsServer => true;
        public ICommonSession? Player => player;

        public void ExecuteCommand(string command) => host.ExecuteCommand(player, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) { }
        public void WriteLine(FormattedMessage message) { }
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }

    /// <summary>
    /// A body the player owns, with a bank balance and savings set.
    /// </summary>
    private sealed class Bench
    {
        public EntityUid Body;
        public EntityCoordinates Coords;
        public Robust.Shared.Network.NetUserId User;
        private IServerPreferencesManager _prefs = default!;
        private MonoCoinsManager _coins = default!;

        public HumanoidCharacterProfile Profile() => (HumanoidCharacterProfile) _prefs.GetPreferences(User).SelectedCharacter;

        public int Bank() => Profile().BankBalance;

        public Task SetFlags(params string[] flags)
        {
            return _prefs.SetProfile(User, _prefs.GetPreferences(User).SelectedCharacterIndex, Profile().WithPersistentData(flags, [], []));
        }

        public long Savings() => _coins.GetMonoCoinsBalance(User) ?? 0;

        public static async Task<Bench> Create(TestPair pair, int bank, long savings)
        {
            var server = pair.Server;
            var entMan = server.EntMan;
            var map = await pair.CreateTestMap();
            var player = pair.Player!;
            var bench = new Bench
            {
                User = player.UserId,
                Coords = map.GridCoords,
                _prefs = server.ResolveDependency<IServerPreferencesManager>(),
                _coins = server.ResolveDependency<MonoCoinsManager>(),
            };

            Task setBank = Task.CompletedTask;
            Task setSavings = Task.CompletedTask;
            await server.WaitPost(() =>
            {
                var mindSys = entMan.System<SharedMindSystem>();
                bench.Body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                mindSys.TransferTo(mindSys.CreateMind(player.UserId).Owner, bench.Body);
                entMan.EnsureComponent<BankAccountComponent>(bench.Body);

                var current = bench._prefs.GetPreferences(player.UserId);
                var profile = (HumanoidCharacterProfile) current.SelectedCharacter;
                setBank = bench._prefs.SetProfile(player.UserId, current.SelectedCharacterIndex, profile.WithBankBalance(bank));
                entMan.System<BankSystem>().RefreshBalance(bench.Body);
                setSavings = bench._coins.SetMonoCoinsBalanceAsync(player.UserId, savings);
            });
            await setBank;
            await setSavings;
            await pair.RunTicksSync(2);

            return bench;
        }
    }
}
