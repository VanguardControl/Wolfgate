#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.BloodTrail;
using Content.Server.Decals;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.BloodTrail;

/// <summary>Blood doesn't pile up over a round: old marks fade and go, and there are only ever so many.</summary>
[TestFixture]
[TestOf(typeof(WGBloodDecalSystem))]
public sealed class BloodMarkAgeTest
{
    private const string Print = "FootprintDragging1";
    private static readonly Box2 Tile = new(-1, -1, 2, 2);

    /// <summary>Blood and the prints of anything else fade and are taken away. What nobody tracks, such as paint, stays as it is.</summary>
    [Test]
    public async Task OldMarksFadeAndGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var decals = server.System<DecalSystem>();
        var marks = server.System<WGBloodDecalSystem>();
        var (fades, gone) = (marks.Fades, marks.Gone);
        uint blood = 0, water = 0, paint = 0;
        try
        {
            await server.WaitAssertion(() =>
            {
                (marks.Fades, marks.Gone) = (TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(7));
                Assert.That(Put(decals, map.Grid, Color.Red, out blood) && Put(decals, map.Grid, Color.Blue, out water) && Put(decals, map.Grid, Color.Green, out paint), Is.True);
                marks.Track(map.Grid, blood, Vector2.Zero, Color.Red);
                marks.Track(map.Grid, water, Vector2.Zero, Color.Blue, blood: false);
            });
            float? Alpha(uint id) => decals.GetDecalsIntersecting(map.Grid, Tile).Where(one => one.Index == id).Select(one => one.Decal.Color?.A).FirstOrDefault();
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() => Assert.That(new[] { Alpha(blood), Alpha(water), Alpha(paint) }, Is.All.EqualTo(1f), "They fade at once."));
            await pair.RunTicksSync(pair.SecondsToTicks(4f));
            await server.WaitAssertion(() =>
            {
                Assert.That(new[] { Alpha(blood), Alpha(water) }, Is.All.InRange(0.1f, 0.9f), "They don't fade.");
                Assert.That(Alpha(paint), Is.EqualTo(1f));
            });
            await pair.RunTicksSync(pair.SecondsToTicks(4f));
            await server.WaitAssertion(() =>
            {
                Assert.That(new[] { Alpha(blood), Alpha(water) }, Is.All.Null, "They never go.");
                Assert.That(Alpha(paint), Is.EqualTo(1f), "Paint goes too.");
            });
        }
        finally
        {
            (marks.Fades, marks.Gone) = (fades, gone);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>One mark more than there may be takes the place of the oldest, and only of that one.</summary>
    [Test]
    public async Task TheOldestMakesRoom()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var decals = server.System<DecalSystem>();
            var marks = server.System<WGBloodDecalSystem>();
            uint first = 0;
            for (var i = 0; i <= WGBloodDecalSystem.Most; i++)
            {
                Assert.That(Put(decals, map.Grid, Color.Red, out var id), Is.True);
                marks.Track(map.Grid, id, Vector2.Zero, Color.Red);
                if (i == 0)
                    first = id;
            }

            var there = decals.GetDecalsIntersecting(map.Grid, Tile).Select(one => one.Index).ToHashSet();
            Assert.That(there, Has.Count.EqualTo(WGBloodDecalSystem.Most));
            Assert.That(there, Does.Not.Contain(first));
            Assert.That(there, Does.Contain(first + 1));
        });
        await pair.CleanReturnAsync();
    }

    private static bool Put(DecalSystem decals, EntityUid grid, Color color, out uint id)
    {
        return decals.TryAddDecal(Print, new EntityCoordinates(grid, Vector2.Zero), out id, color, cleanable: true);
    }
}
