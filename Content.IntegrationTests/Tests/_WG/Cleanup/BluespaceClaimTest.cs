#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.GridClaimer;
using Content.Server._NF.StationEvents.Components;
using Content.Server._NF.StationEvents.Events;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>A grid claimed from a bluespace event outlives the event, and the event's other grids still go.</summary>
[TestFixture]
[TestOf(typeof(BluespaceErrorRule))]
public sealed class BluespaceClaimTest
{
    /// <summary>An event that brings three scrap ships, each of which a banner can claim.</summary>
    private const string Rule = "BluespaceSalvage";

    private const int MaxTicks = 3000;

    [Test]
    public async Task OnlyTheClaimedGridStays()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = entMan.System<GameTicker>();
        var claims = entMan.System<GridClaimerSystem>();
        var grids = new List<EntityUid>();
        EntityUid rule = default;

        await server.WaitPost(() => Assert.That(ticker.StartGameRule(Rule, out rule)));

        // The rule waits before it starts, then loads its grids one after another on the thread pool, in real time.
        for (var tick = 0; tick < MaxTicks && grids.Count == 0; tick++)
        {
            await Task.Delay(1);
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                if (!ticker.IsGameRuleActive(rule) || entMan.HasComponent<WGBluespaceGridLoadComponent>(rule))
                    return;

                var placed = entMan.GetComponent<BluespaceErrorRuleComponent>(rule).GridsUid;
                grids.AddRange(placed);
            });
        }

        Assert.That(grids, Has.Count.GreaterThan(1), "Precondition: the event brought several grids.");
        await server.WaitAssertion(() =>
        {
            // The first one, so that the others come after it when the event ends.
            var claimed = grids[0];
            var tile = server.System<SharedMapSystem>().GetAllTiles(claimed, entMan.GetComponent<MapGridComponent>(claimed)).First().GridIndices;
            var banner = entMan.SpawnAttachedTo("BannerNanotrasen", new EntityCoordinates(claimed, tile.X + 0.5f, tile.Y + 0.5f));
            claims.ClaimGrid(claimed, (banner, entMan.GetComponent<GridClaimerComponent>(banner)));
            Assert.That(entMan.GetComponent<ClaimableGridComponent>(claimed).Claimed, Is.True, "Precondition: the banner claimed the grid.");
            ticker.EndGameRule(rule);
        });

        // They are deleted over several ticks.
        for (var tick = 0; tick < 600 && grids.Skip(1).Any(grid => !entMan.Deleted(grid)); tick++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(grids[0]), Is.False, "A claimed grid went with its event.");
                Assert.That(grids.Skip(1).Where(grid => !entMan.Deleted(grid)), Is.Empty, "A claimed grid kept the event's others from going.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
