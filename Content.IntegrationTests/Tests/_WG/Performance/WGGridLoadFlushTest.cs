#nullable enable
using Content.Server._WG.Performance;
using Content.Shared._WG.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The test pool deletes every entity before it restarts the round, so a grid can lose its map half built.</summary>
[TestFixture]
[TestOf(typeof(WGGridLoadSystem))]
public sealed class WGGridLoadFlushTest
{
    private static readonly ResPath Hull = new("/SharedMaps/_WG/Shipyard/Shuttles/Mieyo/dredger.yml");

    /// <summary>It is let go without an error, which would fail whatever test comes next.</summary>
    [Test]
    public async Task AGridWhoseMapIsGoneIsLetGo([Values] bool restarted)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var loads = server.System<WGGridLoadSystem>();

        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.1f);
            load = loads.Begin(Hull);
        });

        await load.Reading;
        for (var i = 0; i < 100 && load.State != WGGridLoadState.Building; i++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Building), "Test setup: the hull isn't half built.");
            server.EntMan.FlushEntities();
            if (restarted)
                server.EntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Pending, Is.Zero, "It is still being built, with no map to build it on.");
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Failed));
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
