#nullable enable
using System;
using Content.Server.Medical.SuitSensors;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Suit sensors are looked over twice a second, each on its own tick, and still report at their own rate.</summary>
[TestFixture]
[TestOf(typeof(SuitSensorSystem))]
public sealed class WGSuitSensorPaceTest
{
    [Test]
    public async Task SensorsReportAtTheirRateAndNotWhilePaused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var suit = EntityUid.Invalid;
        SuitSensorComponent sensor = default!;

        await server.WaitPost(() =>
        {
            suit = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            sensor = entMan.GetComponent<SuitSensorComponent>(suit);
        });
        await pair.RunSeconds(2);

        var reports = 0;
        var last = TimeSpan.Zero;
        await server.WaitPost(() => last = sensor.NextUpdate);
        var ticks = pair.SecondsToTicks(10);
        for (var i = 0; i < ticks; i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() =>
            {
                if (sensor.NextUpdate != last)
                    reports++;

                last = sensor.NextUpdate;
            });
        }

        Assert.That(reports, Is.InRange(4, 6), "A sensor on a 2 s rate should report five times in 10 s.");

        await server.WaitPost(() => entMan.System<MetaDataSystem>().SetEntityPaused(suit, true));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() => Assert.That(sensor.NextUpdate, Is.EqualTo(last), "A paused sensor reported."));

        await server.WaitPost(() => entMan.DeleteEntity(suit));
        await pair.RunSeconds(1);
        await pair.CleanReturnAsync();
    }
}
