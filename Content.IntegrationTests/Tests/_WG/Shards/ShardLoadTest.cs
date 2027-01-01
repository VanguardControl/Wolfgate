using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Shared._WG.Shards;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>A server that has too much to do holds new zones back, step by step, and lets go again.</summary>
[TestFixture]
[TestOf(typeof(WGShardLoadSystem))]
public sealed class ShardLoadTest
{
    private static readonly WGShardLoadLimit[] Limits = { new(20, 12), new(24, 8), new(28, 5), new(31, 3) };

    private static readonly CVarDef<float>[] Off =
    {
        WGShardCVars.NoHomesMs, WGShardCVars.NoWildMs, WGShardCVars.StoreSoonMs, WGShardCVars.QuietMs,
        WGShardCVars.NoHomesGb, WGShardCVars.NoWildGb, WGShardCVars.StoreSoonGb, WGShardCVars.QuietGb,
    };

    /// <summary>Takes all limits away, as a test must not depend on the computer it runs on.</summary>
    public static void NoLimits(IConfigurationManager cfg)
    {
        foreach (var limit in Off)
        {
            cfg.SetCVar(limit, 0f);
        }
    }

    [TestCase(5f, 50f, WGShardLoadStep.None)]
    [TestCase(20f, 50f, WGShardLoadStep.NoHomes)]
    [TestCase(25f, 50f, WGShardLoadStep.NoWild)]
    [TestCase(40f, 50f, WGShardLoadStep.Quiet)]
    [TestCase(5f, 7f, WGShardLoadStep.NoWild)]
    [TestCase(21f, 4f, WGShardLoadStep.StoreSoon)]
    [TestCase(5f, null, WGShardLoadStep.None)]
    public void TheWorseOfTwoCounts(float ms, float? free, WGShardLoadStep step)
    {
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.None, ms, free), Is.EqualTo(step));
    }

    [Test]
    public void AStepTakesMoreToEndThanToBegin()
    {
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 23, 50), Is.EqualTo(WGShardLoadStep.NoWild));
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 21, 50), Is.EqualTo(WGShardLoadStep.NoHomes));
        Assert.That(WGShardLoadPlanner.Step(Limits, WGShardLoadStep.NoWild, 5, 8.5f), Is.EqualTo(WGShardLoadStep.NoWild));
        Assert.That(WGShardLoadPlanner.Step(new WGShardLoadLimit[] { new(0, 0) }, WGShardLoadStep.NoHomes, 500, 0.1f), Is.EqualTo(WGShardLoadStep.None), "0 turns a limit off");
    }

    /// <summary>Every tick is made to take longer, and then no more.</summary>
    [Test]
    public async Task AStrainedServerMakesNoWildZones()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var load = server.System<WGShardLoadSystem>();
        await server.WaitPost(() =>
        {
            NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(WGShardCVars.NoWildMs, 30f);
            server.CfgMan.SetCVar(WGShardCVars.LoadSeconds, 1f);
            server.CfgMan.SetCVar(WGShardCVars.LoadCalmSeconds, 1f);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
        });
        await Until(pair, () => load.Step == WGShardLoadStep.None && load.TickMs < 15, "the server is calm");
        await server.WaitAssertion(() =>
        {
            Assert.That(load.MayMake("WGShardWild"), Is.True);
            load.Strain(45, TimeSpan.FromMinutes(5));
        });
        await Until(pair, () => load.Step == WGShardLoadStep.NoWild, "wild zones are held back");
        await server.WaitAssertion(() =>
        {
            Assert.That(load.MayMake("WGShardWild"), Is.False);
            Assert.That(load.MayMake("WGShardAsclepiu"), Is.True, "what no step holds back can be made");
            load.Strain(0, TimeSpan.Zero);
        });
        await Until(pair, () => load.Step == WGShardLoadStep.None, "nothing is held back any more");

        // The panel can ask for more, for as long as it keeps asking.
        await server.WaitAssertion(() =>
        {
            load.Ask(WGShardLoadStep.StoreSoon);
            Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.StoreSoon));
            Assert.That(load.Own, Is.EqualTo(WGShardLoadStep.None));
        });
        await pair.RunTicksSync(pair.SecondsToTicks((float) WGShardLoadSystem.AskedLasts.TotalSeconds + 2));
        Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.None), "it has stopped asking");

        // Without zones there is nothing to hold back, and nothing of it is left when they are back.
        await server.WaitPost(() =>
        {
            load.Ask(WGShardLoadStep.Quiet);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
        });
        await pair.RunTicksSync(2);
        Assert.That(load.Step, Is.EqualTo(WGShardLoadStep.None), "zones are off");
        await pair.CleanReturnAsync();
    }

    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 400; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(5);
        }

        Assert.Fail($"Waited too long until {what}.");
    }
}
