using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

[TestFixture, TestOf(typeof(WGLongRoad)), TestOf(typeof(WGCandleField))]
public sealed class WGCathedralStrangeTest
{
    private static readonly Vector2 Third = new(11f, 19f);
    private const float From = 84f;

    /// <summary>Whoever runs never gets out of it, whichever way they go. Whoever walks does, and so does one who begins to walk.</summary>
    [Test]
    public void OnlyWalkingEndsIt([Values(1f, -1f)] float way, [Values(0.25f, 0.5f, 0.9f)] float step)
    {
        var length = Third.Length();
        var along = way > 0 ? 0f : length * 3f;
        var held = false;
        var turns = 0;

        // It doesn't take anybody before they are in the middle.
        for (var i = 0; i < 4000; i++)
        {
            along += way * step;
            held = WGLongRoad.Holds(held, true, along, length);
            var turn = held ? WGLongRoad.Turn(along, length) : 0;
            if (turn != 0)
                turns++;
            Assert.That(turn, Is.Not.EqualTo(way), "It puts them on, not back.");
            along += turn * length;
            Assert.That(along, Is.InRange(0f, length * 3f), "They ran out of it.");
        }

        Assert.That(turns, Is.EqualTo(4000 * step / length).Within(2.5f));
        for (var i = 0; i < 400 && along is > 0f and < 62f; i++)
        {
            along += way * 0.25f;
            held = WGLongRoad.Holds(held, false, along, length);
        }

        Assert.That(held, Is.False);
        Assert.That(way > 0 ? along > length * 2.8f : along <= 0f, Is.True, "Walking doesn't end it.");

        // One who walked past the end and then runs is let be.
        Assert.That(WGLongRoad.Holds(WGLongRoad.Holds(true, false, length * 2f + 1f, length), true, length * 2f + 2f, length), Is.False);
    }

    [Test]
    public void KnowsWhereItIs()
    {
        var on = Vector2.Normalize(Third);
        var side = new Vector2(-on.Y, on.X);
        var (along, off) = WGLongRoad.Where(on * (From + 12f) + side * 3f, Third, From);
        Assert.That(along, Is.EqualTo(12f).Within(0.01f));
        Assert.That(off, Is.EqualTo(3f).Within(0.01f));
        Assert.That(WGLongRoad.Where(-on * (From + 12f), Third, From).Along, Is.LessThan(0f), "The road across from it is one too.");

        // A place named by thirds is where it says it is.
        var back = WGLongRoad.Where(WGLongRoad.At(new Vector2i((int) Third.X, (int) Third.Y), 1.5f, 2f), Third, WGLongRoad.From);
        Assert.That(back.Along, Is.EqualTo(Third.Length() * 1.5f).Within(0.01f));
        Assert.That(back.Off, Is.EqualTo(2f).Within(0.01f));
    }

    /// <summary>A tile by the road and its copies look like the first of them, and go by the clock of the one in the middle.</summary>
    [Test]
    public void ItsThirdsAreAlike()
    {
        var third = new Vector2i((int) Third.X, (int) Third.Y);
        var on = Vector2.Normalize(Third);
        var side = new Vector2(-on.Y, on.X);
        var centre = new Vector2(5041.5f, -4104.5f);
        var numbers = new HashSet<int?>();
        foreach (var off in new[] { -24f, -6f, 0f, 8f, 24f })
        foreach (var along in new[] { 6f, 11f, 16f })
        {
            var first = (on * (From + along) + side * off).Floored();
            var copies = Enumerable.Range(0, 3).Select(n => first + third * n).ToArray();
            Assert.That(copies.Select(tile => WGLongRoad.Source(tile, third)), Is.All.EqualTo(first));
            Assert.That(copies.Select(tile => WGLongRoad.Source(tile + centre.Floored(), centre, third)), Is.All.EqualTo(first + centre.Floored()));
            Assert.That(copies.Select(tile => WGLongRoad.Clock(tile, third)), Is.All.EqualTo(first + third));
            var alike = copies.Select(tile => WGLongRoad.Number(tile + centre.Floored(), centre, third)).Distinct().ToArray();
            Assert.That(alike, Has.Length.EqualTo(1));
            numbers.Add(alike[0]);
        }

        Assert.That(numbers, Has.Count.EqualTo(15).And.None.Null);
        var elsewhere = new Vector2i(-90, 3);
        Assert.That(WGLongRoad.Source(elsewhere, third), Is.EqualTo(elsewhere));
        Assert.That(WGLongRoad.Clock(elsewhere, third), Is.EqualTo(elsewhere));
        Assert.That(WGLongRoad.Clock(elsewhere, Vector2i.Zero), Is.EqualTo(elsewhere), "A world without the road has a clock of its own for it.");
        Assert.That(WGLongRoad.Number(elsewhere + centre.Floored(), centre, third), Is.Null);
        Assert.That(WGLongRoad.Number(elsewhere, centre, Vector2i.Zero), Is.Null);
    }

    /// <summary>A lamp that goes out with the Slipway has copies that do.</summary>
    [Test]
    public void ItsLampsGoOutTogether([Values(22, 16)] int x, [Values(0, 15)] int y)
    {
        var layer = new WGCathedralLayerComponent { Centre = new Vector2(5041.5f, -4104.5f), LongRoad = new Vector2i(x, y) };
        var middle = layer.Centre.Floored();
        var kinds = new HashSet<bool>();
        for (var beside = 0; beside < 3; beside++)
        {
            var tile = middle + WGLongRoad.At(layer.LongRoad, 0.6f, 0f).Floored() + new Vector2i(beside, 0);
            var alike = Enumerable.Range(0, 3).Select(n => WGHandLampComponent.OnACell(tile + layer.LongRoad * n, layer)).Distinct().ToArray();
            Assert.That(alike, Has.Length.EqualTo(1));
            kinds.Add(alike[0]);
        }

        Assert.That(kinds, Has.Count.EqualTo(2));
    }

    [Test]
    public void KnowsWhenItPutSomebodyBack()
    {
        var third = new Vector2i((int) Third.X, (int) Third.Y);
        Assert.That(WGLongRoad.Turned(-Third + new Vector2(0.2f, 0.1f), third), Is.EqualTo(-Third));
        Assert.That(WGLongRoad.Turned(Third, third), Is.EqualTo(Third));
        Assert.That(WGLongRoad.Turned(new Vector2(0.3f, 0.3f), third), Is.Null, "They only ran.");
        Assert.That(WGLongRoad.Turned(new Vector2(Third.X, -Third.Y), third), Is.Null, "Something else put them there.");
        Assert.That(WGLongRoad.Turned(Vector2.Zero, Vector2i.Zero), Is.Null);
    }

    [Test]
    public void CandlesStandInRings()
    {
        var all = Enumerable.Range(0, WGCandleField.Places).Select(WGCandleField.At).ToArray();
        for (var i = 0; i < all.Length; i++)
        {
            Assert.That(all[i].Length(), Is.InRange(2.8f, 9.6f));
            for (var j = 0; j < i; j++)
                Assert.That((all[i] - all[j]).Length(), Is.GreaterThan(0.8f), $"{j} and {i} stand in one another.");
        }

        Assert.That(all[0].Length(), Is.LessThan(all[^1].Length() - 5f), "The first to come aren't the nearest.");
    }

    [Test]
    public void FlamesPoint()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCandleField.Way(new Vector2(40f, 0f)), Is.EqualTo(0));
            Assert.That(WGCandleField.Way(new Vector2(0f, 40f)), Is.EqualTo(4));
            Assert.That(WGCandleField.Way(new Vector2(-40f, 0.1f)), Is.EqualTo(8));
            Assert.That(WGCandleField.Way(new Vector2(0f, -40f)), Is.EqualTo(12));
            Assert.That(WGCandleField.Way(new Vector2(40f, -1f)), Is.EqualTo(0));
            Assert.That(WGCandleField.Way(Vector2.Zero), Is.EqualTo(WGCandleField.Upright));
            Assert.That(WGCandleField.Step(15, 1), Is.EqualTo(0), "It goes the long way round.");
            Assert.That(WGCandleField.Step(1, 15), Is.EqualTo(0));
            Assert.That(WGCandleField.Step(3, WGCandleField.Upright), Is.EqualTo(WGCandleField.Upright));
            Assert.That(WGCandleField.Step(WGCandleField.Unlit, 5), Is.EqualTo(5));
        });
    }
}
