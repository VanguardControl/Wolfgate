using Content.Shared._WG.Psionics.Perception;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>How much power each step of the field stands for.</summary>
[TestFixture, TestOf(typeof(WGFieldSignature))]
public sealed class WGFieldSignatureTest
{
    [TestCase(0f, 1)]
    [TestCase(99f, 1)]
    [TestCase(100f, 2)]
    [TestCase(1_000f, 3)]
    [TestCase(10_000f, 4)]
    [TestCase(100_000f, 5)]
    [TestCase(999_999f, 5)]
    [TestCase(1_000_000f, 6)]
    [TestCase(float.PositiveInfinity, 6)]
    [TestCase(float.NaN, 1)]
    [TestCase(-5f, 1)]
    public void EachStepIsTenTimesTheLast(float watts, int step)
    {
        Assert.That(WGFieldSignature.Step(watts), Is.EqualTo(step));
    }

    [Test]
    public void TheStrongestMachineSetsTheHum()
    {
        var before = -1;
        for (byte strength = 1; strength <= WGFieldSignature.Steps; strength++)
        {
            var background = WGPerception.Background(0, null, false, WGFieldBand.Power, strength);
            Assert.That(background, Is.GreaterThan(before));
            before = background;
        }

        Assert.That(before, Is.LessThan(20), "Standing by a reactor shouldn't drown an Esper by itself.");
        Assert.That(WGPerception.Background(0, null, false, WGFieldBand.Magnetic, 1), Is.EqualTo(8), "A coil is as loud as it ever was.");
    }
}
