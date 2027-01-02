using System;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>Those who wait round the church, and dice that count.</summary>
[TestFixture]
[TestOf(typeof(WGStanding))]
public sealed class WGCathedralAgreementTest
{
    /// <summary>Every place is somebody's own, none is in the church, and the first are by the great door.</summary>
    [Test]
    public void OnePlaceEach()
    {
        var places = new System.Collections.Generic.Dictionary<int, Vector2i>();
        for (var x = -WGStanding.Reach - 2; x <= WGStanding.Reach + 2; x++)
        for (var y = -WGStanding.Reach - 2; y <= WGStanding.Reach + 2; y++)
        {
            if (WGStanding.At(new Vector2i(x, y)) is { } place)
                places.Add(place, new Vector2i(x, y));
        }

        Assert.That(places, Has.Count.EqualTo(WGStanding.Most));
        Assert.That(places.Keys.Min(), Is.Zero);
        Assert.That(places.Keys.Max(), Is.EqualTo(WGStanding.Most - 1));
        Assert.That(places.Values, Has.None.Matches<Vector2i>(tile => Math.Abs(tile.X) < 31 && Math.Abs(tile.Y) < 49));
        Assert.That(WGStanding.Most, Is.GreaterThan(5000), "Too few for a Wall that is never cleared.");

        foreach (var (place, tile) in places)
        {
            Assert.That(WGStanding.Tile(place), Is.EqualTo(tile));
        }

        // With nobody on the Wall they stand before the door, with room between them.
        var first = Enumerable.Range(0, WGStanding.First).Select(place => places[place]).ToArray();
        Assert.That(first.Select(tile => (new Vector2(tile.X, tile.Y) - new Vector2(0f, -51f)).Length()), Has.All.LessThan(40f));
        Assert.That(first.All(tile => WGStanding.Taken(tile, WGStanding.First)), Is.True);
        Assert.That(WGStanding.Taken(places[WGStanding.First], WGStanding.First), Is.False);
    }

    /// <summary>One more for each breath, and round again.</summary>
    [Test]
    public void DiceCount()
    {
        for (var breath = 0; breath < 40; breath++)
        {
            var now = TimeSpan.FromSeconds(breath * WGCathedralBreath.Length + 30);
            Assert.That(WGCathedralChanceSystem.Side(6, now), Is.EqualTo(breath % 6 + 1));
            Assert.That(WGCathedralChanceSystem.Side(20, now), Is.EqualTo(breath % 20 + 1));
        }
    }
}
