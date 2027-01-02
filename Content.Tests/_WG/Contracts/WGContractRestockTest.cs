using System;
using Content.Server._WG.Contracts;
using NUnit.Framework;

namespace Content.Tests._WG.Contracts;

/// <summary>How filled delivery orders open again over time.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class WGContractRestockTest
{
    [TestCase(4.0, 0, 4.0)]
    [TestCase(4.0, 30, 3.0)]
    [TestCase(4.0, 45, 2.5)]
    [TestCase(4.0, 600, 0.0)]
    [TestCase(0.0, 30, 0.0)]
    public void OneOrderOpensEachInterval(double filled, int minutes, double left)
    {
        Assert.That(WGContractSystem.StillFilled(filled, TimeSpan.FromMinutes(minutes), 30f), Is.EqualTo(left).Within(0.0001));
    }

    [Test]
    public void NoIntervalIsNoLimit()
    {
        Assert.That(WGContractSystem.StillFilled(50, TimeSpan.Zero, 0f), Is.Zero);
    }
}
