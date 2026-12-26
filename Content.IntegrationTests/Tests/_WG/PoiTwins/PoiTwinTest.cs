#nullable enable
using System.Numerics;
using Content.Server._NF.GameRule;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PoiTwins;

/// <summary>A point of interest that sits opposite another keeps its distance, and swings aside only as far as a planet makes it.</summary>
[TestFixture]
[TestOf(typeof(PointOfInterestSystem))]
public sealed class PoiTwinTest
{
    private static readonly ProtoId<StarSystemPrototype> Kyphrus = "SystemKyphrus";
    private static ProtoId<PointOfInterestPrototype> Second => "WGDrydockSecond";

    [Test]
    public async Task OppositeSpotsStayClearOfPlanets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pois = server.System<PointOfInterestSystem>();
        var maps = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var mapId);
            server.EntMan.EnsureComponent<StarSystemMapComponent>(map).System = Kyphrus;
            var planets = server.ProtoMan.Index(Kyphrus).Planets;
            var proto = server.ProtoMan.Index(Second);

            foreach (var distance in new[] { proto.MinimumDistance, proto.MaximumDistance })
            {
                for (var bearing = 0; bearing < 360; bearing += 5)
                {
                    var from = Angle.FromDegrees(bearing).ToVec() * distance;
                    var spot = pois.WgOppositeSpot(mapId, proto, from);
                    var apart = Math.Abs(Angle.ShortestDistance(new Angle(-from), new Angle(spot)).Degrees);

                    Assert.That(spot.Length(), Is.EqualTo(distance).Within(1f), $"The spot opposite {bearing} degrees changed distance.");
                    Assert.That(apart, Is.LessThanOrEqualTo(PointOfInterestSystem.WgMaxSwing + 0.1), $"The spot opposite {bearing} degrees isn't opposite.");
                    foreach (var planet in planets)
                    {
                        var at = new Vector2(MathF.Cos(planet.Angle), MathF.Sin(planet.Angle)) * planet.Distance;
                        Assert.That(Vector2.Distance(at, spot), Is.GreaterThanOrEqualTo(PointOfInterestSystem.WgPlanetClearance - 1f),
                            $"The spot opposite {bearing} degrees at {distance} m is in {planet.Planet}'s gravity well.");
                    }
                }
            }

            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
