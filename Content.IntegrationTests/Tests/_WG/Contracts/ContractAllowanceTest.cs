using System.Threading.Tasks;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundAllowance;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.RoundAllowance;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>What the round allowance takes off a contract's pay, and what it leaves alone.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractAllowanceTest
{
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
        var (board, mob, sevastopol) = await ContractRestockTest.SetUp(pair);
        var holder = default(WGContractHolder);
        WGContract run = default!;
        await server.WaitAssertion(() =>
        {
            allowance.Reset();
            server.CfgMan.SetCVar(WGAllowanceCVars.Enforced, limited);
            server.CfgMan.SetCVar(WGAllowanceCVars.PlayerLimit, 400);
            holder = contracts.HolderOf(mob)!.Value;
            run = contracts.PostOffer(ContractRestockTest.Run)!;
            run.Reward = 1000;
            Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
            run.Deposit = 700;
            ContractRestockTest.Deliver(pair, run, sevastopol);
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
            var newcomer = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay;
            var earned = 1000 + (int) MathF.Round(1000 * newcomer);
            var paid = limited ? 400 : earned;
            Assert.That(contracts.Owed(holder), Is.EqualTo(paid + 700));
            Assert.That(allowance.Counted(holder.User), Is.EqualTo(earned), "The deposit was counted as income.");
            allowance.Reset();
        });

        await pair.CleanReturnAsync();
    }
}
