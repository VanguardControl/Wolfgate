using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>When the Shard rises, how long it stays and where.</summary>
[TestFixture]
public sealed class WGCathedralRisingTest
{
    private static readonly WGCathedralPrototype Proto = new();

    [Test]
    public void WaitsLessAndStaysLongerAsAnchorsFall()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCathedralClock.Wait(Proto, 6, 0), Is.EqualTo(TimeSpan.FromMinutes(60)), "the first wait never changes");
            Assert.That(WGCathedralClock.Wait(Proto, 0, 1), Is.EqualTo(TimeSpan.FromMinutes(75)));
            Assert.That(WGCathedralClock.Wait(Proto, 6, 1), Is.EqualTo(TimeSpan.FromMinutes(27)));
            Assert.That(WGCathedralClock.Wait(Proto, 12, 3), Is.EqualTo(TimeSpan.FromMinutes(27)));
            Assert.That(WGCathedralClock.Stay(Proto, 0, 0f), Is.EqualTo(TimeSpan.FromMinutes(30)));
            Assert.That(WGCathedralClock.Stay(Proto, 6, 0f), Is.EqualTo(TimeSpan.FromMinutes(60)));
            Assert.That(WGCathedralClock.Stay(Proto, 6, 1f), Is.EqualTo(TimeSpan.FromMinutes(70)));
            Assert.That(WGCathedralClock.Stay(Proto, 9, 5f), Is.EqualTo(TimeSpan.FromMinutes(70)));
        });
    }

    [Test]
    public void EveryChangeFallsOnAStroke()
    {
        for (var s = 0.0; s < 400; s += 0.37)
        {
            var when = TimeSpan.FromSeconds(s);
            var stroke = WGCathedralClock.OnStroke(when);
            Assert.That(stroke, Is.GreaterThanOrEqualTo(when));
            Assert.That((stroke - when).TotalSeconds, Is.LessThanOrEqualTo(WGCathedralBreath.Length));
            Assert.That(WGCathedralBreath.At(stroke), Is.EqualTo(WGCathedralBreath.Stroke).Within(1e-6));
        }
    }

    [Test]
    public void SteepleBurnsDown()
    {
        var rose = TimeSpan.FromMinutes(10);
        var sinks = TimeSpan.FromMinutes(40);
        Assert.Multiple(() =>
        {
            Assert.That(WGCathedralClock.Left(rose, rose, sinks), Is.EqualTo(1f));
            Assert.That(WGCathedralClock.Left(TimeSpan.FromMinutes(25), rose, sinks), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(WGCathedralClock.Left(sinks, rose, sinks), Is.Zero);
            Assert.That(WGCathedralClock.Left(TimeSpan.FromMinutes(90), rose, sinks), Is.Zero);
            Assert.That(WGCathedralClock.Left(rose, sinks, sinks), Is.Zero);
        });
    }

    /// <summary>Two thousand sectors of the size and crowding real ones have.</summary>
    [Test]
    public void EverySpotKeepsItsDistance()
    {
        var nowhere = 0;
        for (var seed = 0; seed < 2000; seed++)
        {
            var random = new Random(seed);
            var worlds = Points(random, random.Next(5, 10), 8000, 40000);
            var stations = Points(random, random.Next(10, 31), 0, 27000);
            var rifts = Points(random, 4, 82000, 118000);
            var spots = WGCathedralPlacement.Spots(Proto, Vector2.Zero, worlds, stations, rifts,
                new List<(Vector2, float)>(), random);
            if (spots.Count == 0)
            {
                nowhere++;
                continue;
            }

            foreach (var at in spots)
            {
                Assert.That(at.Length(), Is.InRange(Proto.RiseNearest - 1f, Proto.RiseFarthest + 1f));
                Assert.That(worlds.Min(w => (w - at).Length()), Is.GreaterThanOrEqualTo(Proto.FromWorlds));
                Assert.That(stations.Min(s => (s - at).Length()), Is.GreaterThanOrEqualTo(Proto.FromStations));
            }
        }

        Assert.That(nowhere, Is.Zero, "sectors with nowhere for it to rise");
    }

    [Test]
    public void RisesNowhereInACrowdedSector()
    {
        var stations = new List<Vector2>();
        for (var x = -40000; x <= 40000; x += 4000)
        {
            for (var y = -40000; y <= 40000; y += 4000)
            {
                stations.Add(new Vector2(x, y));
            }
        }

        var none = new List<Vector2>();
        Assert.That(WGCathedralPlacement.Spots(Proto, Vector2.Zero, none, stations, none,
            new List<(Vector2, float)>(), new Random(1)), Is.Empty);
    }

    [Test]
    public void RisesWhereMostDied()
    {
        var none = new List<Vector2>();
        var deaths = new List<(Vector2, float)>
        {
            (new Vector2(-25000, 0), 1f),
            (new Vector2(0, 26000), 1f),
            (new Vector2(500, 26500), 1f),
            (new Vector2(-900, 25500), 1f),
        };
        var spots = WGCathedralPlacement.Spots(Proto, Vector2.Zero, none, none, none, deaths, new Random(4));
        Assert.That((spots[0] - new Vector2(0, 26000)).Length(), Is.LessThan(3500f));

        // A relic counts for two, and two of them outweigh three dead.
        deaths.Add((new Vector2(-25100, 100), 4f));
        spots = WGCathedralPlacement.Spots(Proto, Vector2.Zero, none, none, none, deaths, new Random(4));
        Assert.That((spots[0] - new Vector2(-25000, 0)).Length(), Is.LessThan(3500f));

        // A chosen spot goes first, unless it breaks a rule.
        var chosen = new Vector2(21000, -21000);
        Assert.That(WGCathedralPlacement.Spots(Proto, Vector2.Zero, none, none, none, deaths, new Random(4), chosen)[0], Is.EqualTo(chosen));
        Assert.That(WGCathedralPlacement.Spots(Proto, Vector2.Zero, new List<Vector2> { chosen }, none, none, deaths,
            new Random(4), chosen)[0], Is.Not.EqualTo(chosen));
    }

    private static List<Vector2> Points(Random random, int count, float near, float far)
    {
        var points = new List<Vector2>();
        for (var i = 0; i < count; i++)
        {
            var bearing = random.NextDouble() * Math.Tau;
            var distance = near + (far - near) * random.NextDouble();
            points.Add(new Vector2((float) (Math.Cos(bearing) * distance), (float) (Math.Sin(bearing) * distance)));
        }

        return points;
    }
}
