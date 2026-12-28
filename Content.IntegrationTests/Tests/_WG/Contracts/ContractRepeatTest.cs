using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundAllowance;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.RoundAllowance;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>What earlier pay in a round takes off a contract's, and what it leaves alone.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractRepeatTest
{
    /// <summary>A tier 1 courier run from Central to Sevastopol for 1,000 thalers, from ContractStandingTest.</summary>
    private const string Run = "WGTestStandingRun";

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
