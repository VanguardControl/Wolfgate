using System.Collections.Generic;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Regressions for the 2026-12-22 reports about ships and the machines on them.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1222ShipsTest
{
    /// <summary>An upgraded portable scrubber fills to its own limit instead of stopping at a pipe scrubber's (report 2511).</summary>
    [Test]
    public async Task UpgradedScrubberFillsPastThePipeLimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var scrubber = server.System<GasVentScrubberSystem>();
            var filter = new HashSet<Gas> { Gas.CarbonDioxide };
            var tile = new GasMixture(2500f) { Temperature = Atmospherics.T20C };
            tile.AdjustMoles(Gas.CarbonDioxide, 100f);
            var tank = new GasMixture(1000f) { Temperature = Atmospherics.T20C };
            tank.AdjustMoles(Gas.CarbonDioxide, 6000f * tank.Volume / (Atmospherics.R * tank.Temperature));

            Assert.That(scrubber.Scrub(1f, 800f, ScrubberPumpDirection.Scrubbing, filter, tile, tank), Is.False,
                "A pipe scrubber should stop at 50 atmospheres.");
            Assert.That(scrubber.Scrub(1f, 800f, ScrubberPumpDirection.Scrubbing, filter, tile, tank, 8437.5f), Is.True,
                "A tier 4 portable scrubber should keep filling to its own limit.");
        });

        await pair.CleanReturnAsync();
    }
}
