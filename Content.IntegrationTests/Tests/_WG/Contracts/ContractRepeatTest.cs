using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundAllowance;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.RoundAllowance;
using Content.Shared.Administration.Logs;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>What earlier pay in a round takes off a contract's, and what it leaves alone.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractRepeatTest
{
    /// <summary>A tier 1 courier run from Central to Sevastopol for 1,000 thalers, from ContractStandingTest.</summary>
    private const string Run = "WGTestStandingRun";
    private const int CrewId = 992003;

    /// <summary>
    /// The fourth delivery of a kind pays 85%, which its offer says before anybody signs; switched off, every one pays the
    /// same.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task FourthDeliveryPaysLess(bool falloff)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var (board, mob, sevastopol) = await SetUp(pair);
        var holder = default(WGContractHolder);
        await server.WaitAssertion(() =>
        {
            Assert.That(WGContractCVars.RepeatFalloff.DefaultValue, Is.True);
            server.CfgMan.SetCVar(WGContractCVars.RepeatFalloff, falloff);
            holder = contracts.HolderOf(mob)!.Value;
        });

        for (var i = 0; i < 4; i++)
        {
            WGContract run = default!;
            var owed = 0;
            var expected = falloff && i == 3 ? 850 : 1000;
            await server.WaitAssertion(() =>
            {
                run = contracts.PostOffer(Run)!;
                run.Reward = 1000;
                owed = contracts.Owed(holder);
                var offer = contracts.State(mob).Offers.Single(o => o.Id == run.Id);
                Assert.That(offer.Reward, Is.EqualTo(expected), $"Offer {i + 1} showed the wrong pay.");
                Assert.That(offer.PayPool, Is.EqualTo(expected));
                Assert.That(offer.Briefing.Contains("85%"), Is.EqualTo(falloff && i == 3), "The offer didn't say why it pays less.");
                Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
                Deliver(pair, run, sevastopol);
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
                var table = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding");
                var bonus = i switch { 0 => table.NewcomerPay, 3 => table.RegularPay, _ => 0f };
                Assert.That(contracts.Owed(holder) - owed, Is.EqualTo(expected + (int) MathF.Round(expected * bonus)), $"Run {i + 1} was paid wrong.");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Signing alone and joining a crew that did five of the kind before finishing pays what the crew would be paid: 55%.
    /// The admin log names the sum that was paid.
    /// </summary>
    [Test]
    public async Task JoiningACrewAfterSigningGainsNothing()
    {
        // The admin log is only written once a real round runs.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, AdminLogsEnabled = true, DummyTicker = false });
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var (board, mob, sevastopol) = await SetUp(pair);
        var lobbies = (IDictionary) typeof(WGRoundSetupSystem)
            .GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.System<WGRoundSetupSystem>())!;
        var holder = default(WGContractHolder);
        WGContract run = default!;
        await server.WaitAssertion(() =>
        {
            server.System<WGAllowanceSystem>().Reset();
            holder = contracts.HolderOf(mob)!.Value;
            run = contracts.PostOffer(Run)!;
            run.Reward = 1000;
            Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);

            var mate = new NetUserId(Guid.NewGuid());
            var delivered = (Dictionary<(NetUserId User, string Kind), int>) typeof(WGContractSystem)
                .GetField("_delivered", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(contracts)!;
            delivered[(mate, Run)] = 5;
            lobbies[CrewId] = Crew((holder.User, mob), (mate, null));
            Deliver(pair, run, sevastopol);
        });
        await pair.RunTicksSync(90);

        var paid = 0;
        await server.WaitAssertion(() =>
        {
            lobbies.Remove(CrewId);
            Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
            var newcomer = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay;
            paid = 550 + (int) MathF.Round(550 * newcomer);
            Assert.That(contracts.Owed(holder), Is.EqualTo(paid));
        });

        var logs = server.ResolveDependency<IAdminLogManager>();
        await PoolManager.WaitUntil(server, async () =>
        {
            var found = await logs.CurrentRoundLogs(new LogFilter { Search = $"Contract #{run.Id} {Run} completed" });
            return found.Any(log => log.Message.Contains($": {paid} thalers paid"));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A started crew led by the first member, whose members are in the round in the given bodies; null for one who isn't.</summary>
    private static object Crew(params (NetUserId User, EntityUid? Body)[] members)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, CrewId);
        lobbyType.GetField("Host")!.SetValue(lobby, members[0].User);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var (user, body) in members)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Spawned")!.SetValue(member, body != null);
            memberType.GetField("Body")!.SetValue(member, body);
            roster[user] = member;
        }

        return lobby;
    }

    /// <summary>Past the allowance a contract pays less, but the deposit comes back whole and isn't counted as income.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AllowanceLowersPayButNotTheDeposit(bool limited)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var allowance = entMan.System<WGAllowanceSystem>();
        var (board, mob, sevastopol) = await SetUp(pair);
        var holder = default(WGContractHolder);
        WGContract run = default!;
        await server.WaitAssertion(() =>
        {
            allowance.Reset();
            server.CfgMan.SetCVar(WGAllowanceCVars.Contracts, limited);
            server.CfgMan.SetCVar(WGAllowanceCVars.PlayerStep, 400);
            holder = contracts.HolderOf(mob)!.Value;
            run = contracts.PostOffer(Run)!;
            run.Reward = 1000;
            Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
            run.Deposit = 700;
            Deliver(pair, run, sevastopol);
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
            var newcomer = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay;
            var earned = 1000 + (int) MathF.Round(1000 * newcomer);
            var paid = limited ? (int) new WGAllowanceCurve(400, 0.5f, 0.1f).Total(earned) : earned;
            Assert.That(contracts.Owed(holder), Is.EqualTo(paid + 700));
            Assert.That(allowance.View(holder.User)!.Player.Counted, Is.EqualTo(limited ? earned : 0), "The deposit was counted as income.");
            allowance.Reset();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A board at Central, Sevastopol to deliver to, and a player with no bank account, whose pay is owed.</summary>
    private static async Task<(EntityUid Board, EntityUid Mob, EntityUid Sevastopol)> SetUp(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid board = default, mob = default, sevastopol = default;
        await server.WaitPost(() =>
        {
            var central = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier"));
            sevastopol = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol"));
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(central, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Repeater").Owner, mob);
            var contracts = entMan.System<WGContractSystem>();
            _ = contracts.LoadStanding(contracts.HolderOf(mob)!.Value);
        });
        await pair.RunTicksSync(10);
        return (board, mob, sevastopol);
    }

    private static void Deliver(TestPair pair, WGContract run, EntityUid grid)
    {
        var entMan = pair.Server.EntMan;
        foreach (var parcel in run.Items)
        {
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
            entMan.System<SharedTransformSystem>().SetCoordinates(parcel, new EntityCoordinates(grid, 1.5f, 1.5f));
        }
    }
}
