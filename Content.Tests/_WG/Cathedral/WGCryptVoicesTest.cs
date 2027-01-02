using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>What the crypts' shelves say, and when.</summary>
[TestFixture]
[TestOf(typeof(WGCryptVoices))]
public sealed class WGCryptVoicesTest
{
    /// <summary>The shelves along a passage three tiles wide, two wall tiles in three.</summary>
    private static List<Vector2i> Passage(bool across, int seed)
    {
        var random = new Random(seed);
        var shelves = new List<Vector2i>();
        for (var i = 0; i < 195; i++)
        {
            foreach (var side in new[] { -2, 2 })
            {
                if (random.Next(3) != 0)
                    shelves.Add(across ? new Vector2i(side - 40, i + 7) : new Vector2i(i + 7, side - 40));
            }
        }

        return shelves;
    }

    private static List<Vector2i> Near(List<Vector2i> shelves, Vector2 eye)
    {
        return shelves.Where(tile => (tile + new Vector2(0.5f, 0.5f) - eye).Length() <= WGCryptVoices.Reach).ToList();
    }

    /// <summary>About two talk at once within reach, hardly ever nobody, and none beside its like.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void TheyTalk(bool across)
    {
        var (sum, quiet, looks) = (0, 0, 0);
        for (var seed = 0; seed < 5; seed++)
        {
            var shelves = Passage(across, seed);
            for (var i = 15; i < 185; i += 7)
            {
                var near = Near(shelves, across ? new Vector2(-39.5f, i + 7.5f) : new Vector2(i + 7.5f, -39.5f));
                Assert.That(near.Select(WGCryptVoices.Line).Distinct().Count(), Is.EqualTo(near.Count), $"Two shelves by {i} say the same.");
                for (var t = 0.25; t < WGCathedralBreath.Stroke; t += 0.5)
                {
                    var talk = near.Count(tile => WGCryptVoices.Into(tile, t) != null);
                    (sum, looks) = (sum + talk, looks + 1);
                    if (talk == 0)
                        quiet++;
                }
            }
        }

        Assert.That(sum / (float) looks, Is.InRange(1.5f, 2.6f));
        Assert.That(quiet / (float) looks, Is.LessThan(0.06f), "There are gaps in it.");
    }

    /// <summary>On the stroke they stop where they are, and go on from there after it. With nobody to ring for it they never do.</summary>
    [Test]
    public void OnTheStroke()
    {
        var shelves = Passage(false, 1);
        var cut = 0;
        foreach (var tile in shelves)
        {
            Assert.That(WGCryptVoices.Line(tile), Is.InRange(1, WGCryptVoices.Lines));
            for (var t = WGCathedralBreath.Stroke; t < WGCathedralBreath.Length; t += 0.25)
                Assert.That(WGCryptVoices.Into(tile, t), Is.Null);

            if (WGCryptVoices.Into(tile, WGCathedralBreath.Stroke - 0.01) is not { } into || into > WGCryptVoices.Speaks - 0.1)
                continue;

            cut++;
            Assert.That(WGCryptVoices.Into(tile, 0.0), Is.EqualTo(into + 0.01).Within(0.02));
        }

        Assert.That(cut, Is.GreaterThan(10));
        Assert.That(shelves.Any(tile => WGCryptVoices.Into(tile, 70, rung: false) != null), Is.True);
    }

    /// <summary>Round a gap they are quiet, four tiles each way and no more.</summary>
    [Test]
    public void AGap()
    {
        var gaps = new WGCryptGapsComponent { Gaps = new List<Vector2i> { new(10, 5) } };
        Assert.That(gaps.Quiet(new Vector2i(14, 5)), Is.True);
        Assert.That(gaps.Quiet(new Vector2i(12, 7)), Is.True);
        Assert.That(gaps.Quiet(new Vector2i(15, 5)), Is.False);
    }

    /// <summary>Once the alarm is rung, and only then, one line is sung in place of the whole office, and it is heard everywhere.</summary>
    [Test]
    public void TheAlarm()
    {
        Span<float> gains = stackalloc float[WGCathedralSong.Stems];
        foreach (var place in Enum.GetValues<WGCathedralPlace>())
        {
            WGCathedralSong.Levels(gains, place, 1, 250f);
            Assert.That(gains[(int) WGSongStem.Wrath], Is.Zero, $"{place}");
            if (place == WGCathedralPlace.Marsh)
                Assert.That(gains.ToArray(), Has.All.Zero, "The song carries to the marsh.");

            WGCathedralSong.Levels(gains, place, 1, 250f, alarm: true);
            if (place == WGCathedralPlace.Marsh)
            {
                Assert.That(gains.ToArray(), Has.All.Zero, "The alarm carries to the marsh.");
                continue;
            }

            Assert.That(gains[(int) WGSongStem.Wrath], Is.GreaterThanOrEqualTo(0.4f), $"{place}");
            Assert.That(gains[..(int) WGSongStem.Wrath].ToArray(), Has.All.Zero, $"{place}: something goes on under it.");
        }

        WGCathedralSong.Levels(gains, WGCathedralPlace.Church, 0, 0f, silent: WGChoirSides.Both, alarm: true);
        Assert.That(gains.ToArray(), Has.All.Zero, "There is nobody there to sing it.");
    }
}
