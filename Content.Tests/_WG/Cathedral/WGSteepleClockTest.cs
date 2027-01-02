using System;
using Content.Server._WG.Cathedral.Steeple;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>The steeple's 48 candles as a clock.</summary>
[TestFixture]
[TestOf(typeof(WGSteepleClock))]
public sealed class WGSteepleClockTest
{
    /// <summary>One goes out each share of its stay, the last as it sinks, and none by itself out of order.</summary>
    [TestCase(30)]
    [TestCase(60)]
    public void OneByOne(int minutes)
    {
        var rose = TimeSpan.FromMinutes(100);
        var ends = rose + TimeSpan.FromMinutes(minutes);
        var every = (ends - rose) / WGSteepleClock.Candles;
        Assert.That(WGSteepleClock.Burning(rose, ends, every), Is.EqualTo(48));
        Assert.That(WGSteepleClock.Burning(ends, ends, every), Is.Zero);
        Assert.That(WGSteepleClock.Burning(ends - TimeSpan.FromSeconds(1), ends, every), Is.EqualTo(1));
        var left = 48;
        for (var now = rose; now <= ends; now += TimeSpan.FromSeconds(1))
        {
            var burning = WGSteepleClock.Burning(now, ends, every);
            Assert.That(left - burning, Is.InRange(0, 1));
            left = burning;
        }
    }

    /// <summary>However late they are made, as many stay lit as when they were kept from it.</summary>
    [Test]
    public void HeldUp()
    {
        var ends = TimeSpan.FromMinutes(30);
        var every = ends / WGSteepleClock.Candles;
        var now = TimeSpan.FromMinutes(11.3);
        var burning = WGSteepleClock.Burning(now, ends, every);
        for (var late = 0; late < 900; late++)
        {
            var by = TimeSpan.FromSeconds(late);
            Assert.That(WGSteepleClock.Burning(now + by, ends + by, every), Is.EqualTo(burning));
        }
    }

    /// <summary>Under, they are lit again, and the last of them as the bells begin.</summary>
    [Test]
    public void LitAgain()
    {
        TimeSpan since = TimeSpan.FromMinutes(40), bells = TimeSpan.FromMinutes(100);
        Assert.That(WGSteepleClock.Rekindled(since, since, bells), Is.Zero);
        Assert.That(WGSteepleClock.Rekindled(TimeSpan.FromMinutes(70), since, bells), Is.EqualTo(24));
        Assert.That(WGSteepleClock.Rekindled(bells - TimeSpan.FromSeconds(1), since, bells), Is.EqualTo(47));
        Assert.That(WGSteepleClock.Rekindled(bells, since, bells), Is.EqualTo(48));
        Assert.That(WGSteepleClock.Rekindled(since, since, since), Is.EqualTo(48));
    }

    [TestCase(1, 0)]
    [TestCase(12, 0)]
    [TestCase(13, 1)]
    [TestCase(36, 2)]
    [TestCase(48, 3)]
    public void Storeys(int candle, int storey)
    {
        Assert.That(WGSteepleClock.Storey(candle), Is.EqualTo(storey));
    }
}
