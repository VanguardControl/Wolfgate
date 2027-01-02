#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.Planets;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Forecast;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Planets.Forecast;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>A world that isn't on the charts is named to nobody who isn't there: not by the weather forecast, nor by the lobby while it forms.</summary>
[TestFixture]
[TestOf(typeof(WGUnchartedWorldComponent))]
public sealed class UnchartedWorldTest
{
    [Test]
    public async Task OnlyThoseOnItReadItsName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        await EnableFeature(pair);
        // Slow enough to be forming still.
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 64);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 0.2f);
            server.CfgMan.SetCVar(PlanetCVars.GenerationBudget, 1f);
        });
        var space = await pair.CreateTestMap();
        var layers = await BuildStandalone(pair);
        try
        {
            await pair.RunTicksSync(5);
            var network = em.GetComponent<CEZMapComponent>(layers[0]).NetworkUid;
            foreach (var charted in new[] { true, false })
            {
                WGWeatherForecastState forecast = default!, there = default!;
                await server.WaitPost(() =>
                {
                    if (!charted)
                        em.EnsureComponent<WGUnchartedWorldComponent>(network);

                    forecast = Forecast(new EntityCoordinates(space.MapUid, Vector2.Zero));
                    there = Forecast(new EntityCoordinates(layers[0], Vector2.Zero));
                });
                var name = em.GetNetEntity(network);
                var forming = server.System<WGWorldFormingSystem>().Measure();
                Assert.That(forming.Worlds, Has.Count.EqualTo(1), "It doesn't form.");
                await client.WaitAssertion(() =>
                {
                    var (lobby, hud) = (new WGWorldFormingBar(compact: false), new WGWorldFormingBar(compact: true));
                    lobby.Show(forming);
                    hud.ShowWorld(forming.Worlds[0]);
                    Assert.Multiple(() =>
                    {
                        Assert.That(forecast.Worlds.Any(world => world.World == name), Is.EqualTo(charted), $"The forecast, charted: {charted}.");
                        Assert.That(there.Selected, Is.EqualTo(name), $"The forecast on the world itself, charted: {charted}.");
                        Assert.That(lobby.Visible, Is.EqualTo(charted), $"The lobby, charted: {charted}.");
                        Assert.That(hud.Title, Does.Contain("Asclepiu"), $"Somebody over it, charted: {charted}.");
                    });
                });
            }
        }
        finally
        {
            await Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
        return;

        WGWeatherForecastState Forecast(EntityCoordinates at)
        {
            var console = em.SpawnAttachedTo("WGComputerWeatherForecast", at);
            var state = server.System<WGWeatherForecastConsoleSystem>().BuildState((console, em.GetComponent<WGWeatherForecastConsoleComponent>(console)));
            em.DeleteEntity(console);
            return state;
        }
    }
}
