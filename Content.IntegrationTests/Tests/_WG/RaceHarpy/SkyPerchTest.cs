#nullable enable
using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.Perch;
using Content.Server._WG.RaceHarpy.Perch;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Perch;
using Content.Shared._WG.RaceHarpy.Perch;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A Harpy lands on tall things out of the air, only under open sky, and one solid hit knocks it off.</summary>
[TestFixture]
[TestOf(typeof(WGSkyPerchSystem))]
public sealed class SkyPerchTest
{
    [Test]
    public async Task LandsOutOfTheAirAndTakesOffAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var landing = entMan.System<WGSkyPerchSystem>();
        var flight = entMan.System<CEZFlightSystem>();

        EntityUid harpy = default;
        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.OpenTile);
            var locker = HarpyTestKit.Place(entMan, grid, "LockerSteel", 2, 2);
            var far = HarpyTestKit.Place(entMan, grid, "FloraRockSolid", 4, 4);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, "MobHarpy", 1, 2);
            Entity<WGSkyPercherComponent> percher = (harpy, entMan.GetComponent<WGSkyPercherComponent>(harpy));
            var flyer = entMan.GetComponent<CEZFlyerComponent>(harpy);
            var start = entMan.GetComponent<TransformComponent>(harpy).LocalPosition;

            Assert.That(entMan.System<WGPerchSystem>().IsFurniture(far), Is.True, "a boulder is no perch");
            Assert.That(landing.TryLand(percher, locker), Is.False, "it landed without flying");
            Assert.That(landing.TryTakeOff(harpy), Is.False, "it took off from a perch it isn't on");

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            Assert.That(landing.TryLand(percher, far), Is.False, "it landed out of reach");
            Assert.That(landing.TryLand(percher, locker), Is.True);
            Assert.That(entMan.GetComponent<WGPerchedComponent>(harpy).Spot, Is.EqualTo(locker));
            Assert.That(flyer.Active, Is.False, "it still flies while it sits");

            Assert.That(landing.TryTakeOff(harpy), Is.True);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.False);
            Assert.That(flyer.Active, Is.True, "it needs a wind-up");
            Assert.That((entMan.GetComponent<TransformComponent>(harpy).LocalPosition - start).Length(), Is.LessThan(0.01f),
                "the perch led it somewhere else");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsOpenSkyAndFallsWhenHit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var landing = entMan.System<WGSkyPerchSystem>();
        var flight = entMan.System<CEZFlightSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, tiles, map.Grid, HarpyTestKit.IndoorTile);
            var locker = HarpyTestKit.Place(entMan, grid, "LockerSteel", 2, 2);
            var harpy = HarpyTestKit.PlaceBody(entMan, grid, "MobHarpy", 1, 2, godmode: false);
            Entity<WGSkyPercherComponent> percher = (harpy, entMan.GetComponent<WGSkyPercherComponent>(harpy));

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            Assert.That(landing.TryLand(percher, locker), Is.False, "it landed on a locker in a corridor");

            HarpyTestKit.LayFloor(entMan, tiles, map.Grid, HarpyTestKit.OpenTile);
            Assert.That(landing.TryLand(percher, locker), Is.True);
            Assert.That(entMan.GetComponent<WGPercherComponent>(harpy).Guns, Is.EqualTo(WGPerchGuns.OneHanded));

            var scratch = new WolfmedBodyHitEvent(1);
            entMan.EventBus.RaiseLocalEvent(harpy, ref scratch);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.True, "a scratch knocked it off");

            var hit = new WolfmedBodyHitEvent(5);
            entMan.EventBus.RaiseLocalEvent(harpy, ref hit);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.False, "a solid hit left it up there");
            Assert.That(entMan.System<StandingStateSystem>().IsDown(harpy), Is.True, "it landed on its feet");
            Assert.That(landing.TryTakeOff(harpy), Is.False, "it flew off while it was down");
        });

        await pair.CleanReturnAsync();
    }
}