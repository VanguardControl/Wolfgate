#nullable enable
using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.RaceHarpy.Wind;
using Content.Server._WG.WolfWeather;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceHarpy.Wind;
using Content.Shared._WG.WolfWeather;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Damage.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A strong wind holds a flying Harpy up and carries it off. A calm day, a roof, a hardsuit or a hit doesn't let it.</summary>
[TestFixture]
[TestOf(typeof(WGWindRideSystem))]
public sealed class WindRideTest
{
    private static readonly ProtoId<WolfWeatherPrototype> Sandstorm = "WGSandstorm";
    private static readonly ProtoId<WolfWeatherPrototype> Drizzle = "WGRainLight";
    private static readonly ProtoId<WolfWeatherPrototype> Thunder = "WGThunderstorm";

    [Test]
    public async Task HoversForFreeAndDrifts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var riding = entMan.System<WGWindRideSystem>();
        var flight = entMan.System<CEZFlightSystem>();
        var weather = entMan.System<WolfWeatherSystem>();

        EntityUid harpy = default;
        var start = 0f;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.OpenTile, 16);
            harpy = HarpyTestKit.PlaceBody(entMan, map.Grid.Owner, "MobHarpy", 2, 8, godmode: false);
            start = entMan.GetComponent<TransformComponent>(harpy).LocalPosition.X;

            weather.SetWeather(map.MapUid, Sandstorm, null);
            Assert.That(riding.TryRide(Rider()), Is.False, "it rides the wind on foot");
            Assert.That(flight.TryActivateFlight(harpy), Is.True);

            weather.SetWeather(map.MapUid, Drizzle, null);
            Assert.That(riding.TryRide(Rider()), Is.False, "a light breeze holds it up");

            weather.SetWeather(map.MapUid, Sandstorm, null);
            Assert.That(riding.TryRide(Rider()), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(harpy).Active, Is.True);
            Assert.That(Rider().Comp.Riding, Is.True);
            Assert.That(Tiredness(), Is.Zero, "hovering on the wind tired it");
            Assert.That(entMan.GetComponent<TransformComponent>(harpy).LocalPosition.X - start, Is.GreaterThan(2f), "the wind didn't carry it");

            weather.SetWeather(map.MapUid, null, null);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Rider().Comp.Riding, Is.False, "it rides a wind that has died down");
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(harpy).Active, Is.True, "it fell when the wind died down");
            Assert.That(Tiredness(), Is.GreaterThan(0f), "hovering is free without wind");
        });

        await pair.CleanReturnAsync();

        Entity<WGWindRiderComponent> Rider() => (harpy, entMan.GetComponent<WGWindRiderComponent>(harpy));
        float Tiredness() => entMan.GetComponent<StaminaComponent>(harpy).StaminaDamage;
    }

    [Test]
    public async Task EndsWithAHitARoofOrAHardsuit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var riding = entMan.System<WGWindRideSystem>();
        var flight = entMan.System<CEZFlightSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, tiles, map.Grid, HarpyTestKit.IndoorTile);
            var harpy = HarpyTestKit.PlaceBody(entMan, map.Grid.Owner, "MobHarpy", 2, 2);
            Entity<WGWindRiderComponent> rider = (harpy, entMan.GetComponent<WGWindRiderComponent>(harpy));
            var flyer = entMan.GetComponent<CEZFlyerComponent>(harpy);
            entMan.System<WolfWeatherSystem>().SetWeather(map.MapUid, Sandstorm, null);

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            Assert.That(riding.TryRide(rider), Is.False, "the wind blows indoors");

            HarpyTestKit.LayFloor(entMan, tiles, map.Grid, HarpyTestKit.OpenTile);
            Assert.That(riding.TryRide(rider), Is.True);
            var hit = new WolfmedBodyHitEvent(1);
            entMan.EventBus.RaiseLocalEvent(harpy, ref hit);
            Assert.That(rider.Comp.Riding, Is.False);
            Assert.That(flyer.Active, Is.False, "a hit didn't end the flight");

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            var suit = HarpyTestKit.Place(entMan, map.Grid.Owner, "ClothingOuterHardsuitEngineering", 2, 2);
            Assert.That(entMan.System<InventorySystem>().TryEquip(harpy, suit, "outerClothing", force: true), Is.True);
            Assert.That(riding.TryRide(rider), Is.False, "the wind holds up a hardsuit");

            // Someone in the air above takes the odds of the storm below: small, but not none.
            var lightning = server.ProtoMan.Index(Thunder).Lightning!;
            Assert.That(WGWindRideSystem.StrikeOdds(lightning), Is.GreaterThan(0f).And.LessThan(0.01f));
        });

        await pair.CleanReturnAsync();
    }
}