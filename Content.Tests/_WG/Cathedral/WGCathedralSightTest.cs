using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Sight;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>How much of the Shard as it is sung somebody sees, and at which point of it each thing turns.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralSight))]
public sealed class WGCathedralSightTest
{
    [TestCase(0f, false, true, 0f)]
    [TestCase(45f, false, true, 0f)]
    [TestCase(60f, false, true, WGCathedralSight.Doors)]
    [TestCase(70f, false, true, 0.5f)]
    [TestCase(95f, false, true, 1f)]
    [TestCase(0f, true, true, 1f)]
    [TestCase(100f, true, false, 0f)]
    public void HowMuch(float drift, bool shut, bool carries, float sees)
    {
        Assert.That(WGCathedralSight.Of(drift, shut, carries), Is.EqualTo(sees).Within(0.001f));
    }

    /// <summary>Everything turns somewhere between nothing and all of it, and as many at one point as at another.</summary>
    [Test]
    public void EachAtItsOwnPoint()
    {
        var points = Enumerable.Range(1, 5000).Select(WGCathedralSight.Point).ToArray();
        Assert.That(points, Has.All.InRange(0.1f, 0.9f));
        for (var tenth = 1; tenth < 9; tenth++)
        {
            Assert.That(points.Count(point => point >= tenth / 10f && point < (tenth + 1) / 10f), Is.InRange(520, 730), $"From {tenth} tenths.");
        }

        var picks = Enumerable.Range(1, 5000).Select(i => WGCathedralSight.Pick(i, 7)).ToArray();
        Assert.That(picks.Distinct().Count(), Is.EqualTo(7));
        Assert.That(picks, Has.All.InRange(0, 6));
    }

    /// <summary>The lights that show somebody the way are ahead of them and by it, not behind them nor on another road.</summary>
    [TestCase(0f, 0f, false)]
    [TestCase(-3f, 0f, false)]
    [TestCase(10f, 0f, true)]
    [TestCase(20f, 8f, true)]
    [TestCase(39f, 2f, true)]
    [TestCase(46f, 0f, true)]
    [TestCase(20f, 25f, false)]
    [TestCase(90f, 0f, false)]
    public void OnTheWay(float x, float y, bool shows)
    {
        Assert.That(WGCathedralSight.OnTheWay(Vector2.Zero, new Vector2(40f, 0f), new Vector2(x, y)), Is.EqualTo(shows));
    }

    /// <summary>The ground comes up in patches: a tile is seldom far from its neighbour, and all of it comes in the end.</summary>
    [Test]
    public void TheGroundInPatches()
    {
        var near = 0f;
        var (least, most) = (1f, 0f);
        var early = 0;
        const int side = 120;
        for (var x = -side; x < side; x++)
        for (var y = -side; y < side; y++)
        {
            var here = WGCathedralSight.Ground(new Vector2i(x, y));
            (least, most) = (System.Math.Min(least, here), System.Math.Max(most, here));
            near += System.Math.Abs(here - WGCathedralSight.Ground(new Vector2i(x + 1, y)));
            if (here < 0.5f)
                early++;
        }

        const float tiles = 4f * side * side;
        Assert.That(least, Is.InRange(0.1f, 0.2f));
        Assert.That(most, Is.InRange(0.8f, 0.9f));
        Assert.That(near / tiles, Is.LessThan(0.13f));
        Assert.That(early / tiles, Is.InRange(0.4f, 0.6f));
    }
}
