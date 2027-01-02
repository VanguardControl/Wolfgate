using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Laws;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>The breath: it closes where it opened, its stones all come home, and the hand keeps time.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralBreath))]
public sealed class WGCathedralBreathTest
{
    private static readonly float[] Chapels = { 0.3f, 1.4f, 2.4f, 3.44f, 4.54f, 5.54f };

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Test]
    public void ItOpensAndShutsWithNoSeam()
    {
        Assert.That(WGCathedralBreath.Open(0), Is.Zero);
        Assert.That(WGCathedralBreath.Open(30), Is.EqualTo(1f).Within(1e-4));
        Assert.That(WGCathedralBreath.Open(68), Is.Zero.Within(1e-4));
        for (var t = 0d; t < 72; t += 0.05)
        {
            Assert.That(WGCathedralBreath.Open(t), Is.InRange(-1e-5f, 1.00001f));
            Assert.That(Math.Abs(WGCathedralBreath.Open((t + 0.05) % 72) - WGCathedralBreath.Open(t)), Is.LessThan(0.006), $"It jumps at {t:0.00} s.");
            for (var rank = 0; rank < 5; rank++)
                Assert.That(Math.Abs(WGCathedralBreath.Out((t + 0.05) % 72, rank, 1f) - WGCathedralBreath.Out(t, rank, 1f)), Is.LessThan(0.012));
        }
    }

    [Test]
    public void TheWindCarriesTheAshOutAndTheSameWayHome()
    {
        var gone = 0d;
        var furthest = 0d;
        for (var t = 0d; t < 72; t += 0.01)
        {
            // Three tiles a second at its strongest.
            gone += 3 * WGCathedralBreath.Wind(t) * 0.01;
            furthest = Math.Max(furthest, gone);
        }

        Assert.That(gone, Is.Zero.Within(0.1), "A flake didn't come home.");
        Assert.That(furthest, Is.EqualTo(WGCathedralBreath.Drift).Within(0.2));
        Assert.That(WGCathedralBreath.Wind(14), Is.EqualTo(1f).Within(0.02));
        Assert.That(WGCathedralBreath.Wind(70), Is.Zero);
    }

    [Test]
    public void EveryStoneIsHomeForTheStroke()
    {
        for (var rank = 0; rank < 5; rank++)
        for (var place = 0f; place <= 1f; place += 0.25f)
        {
            for (var t = 68d; t < 76; t += 0.25)
                Assert.That(WGCathedralBreath.Out(t % 72, rank, place), Is.Zero.Within(1e-4), $"Rank {rank} at {t}");
            Assert.That(WGCathedralBreath.Out(30, rank, place), Is.EqualTo(1f).Within(1e-3), $"Rank {rank} never went.");
        }
    }

    [Test]
    public void TheLampsDipBeforeTheStroke()
    {
        Assert.That(WGCathedralBreath.Lamps(67.4), Is.EqualTo(1f));
        Assert.That(WGCathedralBreath.Lamps(68), Is.EqualTo(WGCathedralBreath.Lamps(71.9)).And.LessThan(0.6f));
        Assert.That(WGCathedralBreath.Lamps(1), Is.EqualTo(1f));
        for (var t = 0d; t < 72; t += 0.02)
            Assert.That(Math.Abs(WGCathedralBreath.Lamps((t + 0.02) % 72) - WGCathedralBreath.Lamps(t)), Is.LessThan(0.05), $"They flicker at {t:0.00} s.");
    }

    [Test]
    public void TheStrokeIsTheLastFourSeconds()
    {
        Assert.That(Enumerable.Range(0, 720).Count(i => WGCathedralBreath.Held(i / 10d)), Is.EqualTo(40));
        Assert.That(WGCathedralBreath.NextStroke(At(10)), Is.EqualTo(At(68)));
        Assert.That(WGCathedralBreath.NextStroke(At(72 * 9 + 70)), Is.EqualTo(At(72 * 9 + 68)));
    }

    [Test]
    public void EveryVoiceHasTheTuneOnceInABreath()
    {
        for (var breath = 0; breath < 2; breath++)
        {
            var turns = new Dictionary<WGSongPart, int>();
            for (var second = 0; second < 72; second++)
            {
                if (WGCathedralBreath.Turn(At(breath * 72 + second)) is { } part)
                    turns[part] = turns.GetValueOrDefault(part) + 1;
                else
                    Assert.That(second, Is.AnyOf(Enumerable.Range(0, 4).Concat(Enumerable.Range(64, 8)).Cast<object>().ToArray()));
            }

            Assert.That(turns.Values, Is.EqualTo(new[] { 16, 16, 16, 16 }));
        }
    }

    /// <summary>The button to hum with goes by this: it is either now or the very next time that the part has the tune.</summary>
    [Test]
    public void TheNextTurn([Values] WGSongPart part)
    {
        for (var second = 0; second < 72 * 3; second++)
        {
            var now = At(second);
            var (from, to) = WGCathedralBreath.NextTurn(part, now);
            Assert.That(to - from, Is.EqualTo(At(16)));
            Assert.That(from <= now, Is.EqualTo(WGCathedralBreath.Turn(now) == part), $"It is wrong about {second} s.");
            Assert.That(WGCathedralBreath.Turn(from), Is.EqualTo(part));
            Assert.That(WGCathedralBreath.Turn(to - At(0.1)), Is.EqualTo(part));
            Assert.That(WGCathedralBreath.Turn(to), Is.Not.EqualTo(part));
            for (var before = now; before < from; before += At(1))
            {
                Assert.That(WGCathedralBreath.Turn(before), Is.Not.EqualTo(part), $"It leaves out a turn after {second} s.");
            }
        }
    }

    [Test]
    public void TheHandKeepsTime()
    {
        var rested = new HashSet<int>();
        var before = WGCathedralBreath.Hand(At(0), Chapels);
        for (var t = 0d; t < 432; t += 0.1)
        {
            var now = At(t);
            var hand = WGCathedralBreath.Hand(now, Chapels);
            var moved = Math.IEEERemainder(hand - before, Math.Tau);
            Assert.That(moved, Is.InRange(-1e-4, 0.01), $"The hand went back or jumped at {t:0.0} s.");
            before = hand;

            if (!WGCathedralBreath.Held(WGCathedralBreath.At(now)))
                continue;

            var over = WGCathedralBreath.Over(now, 6);
            rested.Add(over);
            Assert.That(Math.IEEERemainder(hand - Chapels[over], Math.Tau), Is.Zero.Within(1e-4));
            Assert.That(WGCathedralBreath.OverNext(over, now), Is.EqualTo(WGCathedralBreath.NextStroke(now)));
            var chapel = 205f * new Vector2(MathF.Cos(Chapels[over]), MathF.Sin(Chapels[over]));
            Assert.That(WGCathedralBreath.InHand(chapel, now, Chapels), Is.True);
            Assert.That(WGCathedralBreath.InHand(-chapel, now, Chapels), Is.False);
        }

        Assert.That(rested, Has.Count.EqualTo(6));
        // With nobody at the bell it is still on its way when it would have rested, and there as the next breath begins.
        var there = WGCathedralBreath.Hand(At(72), Chapels, rests: false);
        Assert.That(Math.IEEERemainder(there - WGCathedralBreath.Hand(At(70), Chapels), Math.Tau), Is.Zero.Within(1e-4));
        Assert.That(Math.IEEERemainder(there - WGCathedralBreath.Hand(At(70), Chapels, rests: false), Math.Tau), Is.InRange(0.005, 0.2));
        Assert.That(WGCathedralBreath.OverNext(2, At(0)), Is.EqualTo(At(2 * 72 + 68)));
        Assert.That(WGCathedralBreath.OverNext(0, At(73)), Is.EqualTo(At(6 * 72 + 68)));
    }
}
