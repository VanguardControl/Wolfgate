using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Planets;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Planets;

[TestFixture, TestOf(typeof(WGRepeat))]
public sealed class WGRepeatTest
{
    private const float From = 84f, Half = 26f;
    private const int Times = 4;

    /// <summary>A tile and the one a step on from it have the same ground, however the line lies.</summary>
    [TestCase(22, 0)]
    [TestCase(0, -22)]
    [TestCase(19, 11)]
    [TestCase(11, 19)]
    [TestCase(-14, 17)]
    [TestCase(-11, -19)]
    [TestCase(8, 6)]
    public void EachTimeIsTheSame(int x, int y)
    {
        var step = new Vector2i(x, y);
        var counted = new int[Times];
        var wrong = new List<Vector2i>();
        foreach (var at in Around(step))
        {
            var time = WGRepeat.Which(at, step, From, Times, Half);
            var next = WGRepeat.Which(at + step, step, From, Times, Half);
            if (time < 0)
            {
                // What comes before them is let be, and so is what lies beside them.
                if (WGRepeat.Source(at, step, From, Times, Half) != at || next > 0)
                    wrong.Add(at);
                continue;
            }

            counted[time]++;
            if (next != (time + 1 < Times ? time + 1 : -1)
                || WGRepeat.Source(at, step, From, Times, Half) != at - step * time
                || next > 0 && WGRepeat.Source(at + step, step, From, Times, Half) != WGRepeat.Source(at, step, From, Times, Half))
                wrong.Add(at);
        }

        Assert.That(wrong, Is.Empty);
        Assert.That(counted, Is.All.EqualTo(counted[0]));
        Assert.That(counted[0], Is.InRange(step.Length * Half * 2f, step.Length * (Half + 3f) * 2f));
    }

    /// <summary>Everything within its width belongs to it, and where one time ends and the next begins isn't a straight line.</summary>
    [Test]
    public void ItHasNoStraightEdge()
    {
        var step = new Vector2i(22, 0);
        var begins = new List<int>();
        for (var y = -(int) Half + 1; y < Half; y++)
        {
            var first = Enumerable.Range(0, 200).First(x => WGRepeat.Which(new Vector2i(x, y), step, From, Times, Half) == 1);
            Assert.That(first, Is.InRange(From + 22 - 5, From + 22 + 1), $"The second begins at {first} on row {y}.");
            begins.Add(first);
        }

        Assert.That(begins.Distinct().Count(), Is.GreaterThan(3));
        Assert.That(begins.Zip(begins.Skip(1), (a, b) => System.Math.Abs(a - b)).Max(), Is.LessThan(4), "It is torn.");
    }

    /// <summary>With no step there is nothing to repeat.</summary>
    [Test]
    public void NothingRepeatsWithoutAStep()
    {
        Assert.That(WGRepeat.Which(new Vector2i(90, 3), Vector2i.Zero, From, Times, Half), Is.EqualTo(-1));
        Assert.That(WGRepeat.Source(new Vector2i(90, 3), Vector2i.Zero, From, Times, Half), Is.EqualTo(new Vector2i(90, 3)));
    }

    private static IEnumerable<Vector2i> Around(Vector2i step)
    {
        var far = (int) (From + step.Length * Times + Half) + 4;
        for (var x = -far; x <= far; x++)
        for (var y = -far; y <= far; y++)
        {
            yield return new Vector2i(x, y);
        }
    }
}
