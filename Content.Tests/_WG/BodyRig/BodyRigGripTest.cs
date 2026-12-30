using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Gaps that a human's hands leave in the art of weapons are closed from both sides, and nothing else is.</summary>
[TestFixture]
[TestOf(typeof(BodyRigGrip))]
public sealed class BodyRigGripTest
{
    private const int Size = BodyRigRules.FrameSize;
    private const int South = 0;

    private BodyRigHuman _human = default!;
    private (int X, int Y) _hand;

    [OneTimeSetUp]
    public void LoadHuman()
    {
        _human = new BodyRigHuman(BodyRigTestPixels.HumanSheets());
        var hand = Enumerable.Range(0, Size * Size).Where(i => _human.Shown[South][i] == (int) BodyRigWear.RHand - 1).ToList();
        _hand = ((int) hand.Average(i => i % Size), (int) hand.Average(i => i / Size));
    }

    /// <summary>Art of blocks, each of its own colour.</summary>
    private static byte[] Art(int size, params (int Left, int Top, int Width, int Height, byte Red)[] blocks)
    {
        var art = new byte[size * size * 4];
        foreach (var (left, top, width, height, red) in blocks)
        {
            for (var i = 0; i < width * height; i++)
            {
                new byte[] { red, 0, 0, 255 }.CopyTo(art, ((top + i / width) * size + left + i % width) * 4);
            }
        }

        return art;
    }

    [Test]
    public void ClosesTheGapOfAHand([Values(32, 48)] int size)
    {
        // A handle two pixels thick on both sides of the hand, or in larger art around the same place.
        var edge = (size - Size) / 2;
        var (x, y) = (_hand.X + edge, _hand.Y + edge);
        var art = Art(size, (x - 5, y, 4, 2, 10), (x + 2, y, 8, 2, 20));
        var closed = BodyRigGrip.Close(_human, South, art, size)!.Value;
        Assert.That(closed.Added.Count(added => added), Is.EqualTo(6), "Three across, two thick.");
        for (var i = 0; i < size * size; i++)
        {
            if (art[i * 4 + 3] > 0)
                Assert.That((closed.Art[i * 4], closed.Added[i]), Is.EqualTo((art[i * 4], false)), "Its own pixels stay.");
            else if (!closed.Added[i])
                Assert.That(closed.Art[i * 4 + 3], Is.Zero, "Nothing else is drawn.");
        }

        Assert.That(closed.Art[(y * size + x - 1) * 4], Is.EqualTo(10), "The left of it goes on from the left,");
        Assert.That(closed.Art[(y * size + x + 1) * 4], Is.EqualTo(20), "the right from the right.");
    }

    [Test]
    public void LeavesOtherGaps()
    {
        var (x, y) = _hand;
        Assert.That(BodyRigGrip.Close(_human, South, new byte[Size * Size * 4], Size), Is.Null, "There is nothing.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (2, y, 10, 2, 10)), Size), Is.Null, "It is whole.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (2, 1, 4, 2, 10), (9, 1, 4, 2, 20)), Size), Is.Null, "No hand is there.");
        Assert.That(BodyRigGrip.Close(_human, South, Art(Size, (Math.Max(0, x - 6), y, 2, 2, 10), (x + 6, y, 8, 2, 20)), Size), Is.Null, "It is too long.");
    }

    [Test]
    public void FindsTheLongSide()
    {
        double Axis(params (int X, int Y)[] points) => BodyRigGrip.Axis(new List<Vector2>(points.Select(point => new Vector2(point.X, point.Y))));
        Assert.That(Axis((0, 0), (5, 0), (9, 0)), Is.Zero.Within(0.01), "Level.");
        Assert.That(Axis((0, 0), (5, 5), (9, 9)), Is.EqualTo(45).Within(0.01), "Down to the right.");
        Assert.That(Axis((0, 9), (5, 4), (9, 0)), Is.EqualTo(-45).Within(0.01), "Up to the right.");
        Assert.That(Axis((3, 0), (3, 4), (3, 9)), Is.EqualTo(-90).Within(0.01), "Upright.");
        Assert.That(Axis(), Is.Zero, "Nothing.");
    }
}
