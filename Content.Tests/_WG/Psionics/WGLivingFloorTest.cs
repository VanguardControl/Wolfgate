using Content.Shared._WG.Psionics.Lab;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Psionics;

/// <summary>The size and brightness of the pool an Esper makes in the sensor floor.</summary>
[TestFixture, TestOf(typeof(WGLivingFloor))]
public sealed class WGLivingFloorTest
{
    [Test]
    public void ThePoolFadesOutwardAndEnds()
    {
        var before = 2f;
        for (var distance = 0f; distance < WGLivingFloor.Reach; distance += 0.4f)
        {
            var level = WGLivingFloor.Level(distance, 1f);
            Assert.That(level, Is.LessThan(before));
            before = level;
        }

        Assert.That(WGLivingFloor.Level(0f, 1f), Is.EqualTo(1f));
        Assert.That(WGLivingFloor.Level(WGLivingFloor.Reach, 1f), Is.Zero);
        Assert.That(WGLivingFloor.Level(0f, 0f), Is.Zero, "Somebody the floor can't feel lit it.");
    }

    [Test]
    public void NoiseEatsTheEdgeFirst()
    {
        var quiet = WGLivingFloor.Quiet(0);
        var loud = WGLivingFloor.Quiet(3);
        Assert.That(loud, Is.LessThan(quiet));
        Assert.That(WGLivingFloor.Level(2f, loud), Is.Zero, "The edge should go in the noise.");
        Assert.That(WGLivingFloor.Level(0f, loud), Is.GreaterThan(0.7f), "The cell underfoot should be left.");
    }

    [Test]
    public void StillnessSpreadsThePool()
    {
        Assert.That(WGLivingFloor.Level(2.5f, 1f, true), Is.GreaterThan(WGLivingFloor.Level(2.5f, 1f)));
    }

    [Test]
    public void DarkColoursCanBeReadAndBrightOnesAreLeftAlone()
    {
        var teal = Color.FromHex("#66F4D5");
        Assert.That(WGLivingFloor.Readable(teal), Is.EqualTo(teal));
        var navy = WGLivingFloor.Readable(Color.FromHex("#100030"));
        Assert.That(0.2126f * navy.R + 0.7152f * navy.G + 0.0722f * navy.B, Is.EqualTo(0.35f).Within(0.01f));
        Assert.That(navy.B, Is.GreaterThan(navy.R).And.GreaterThan(navy.G), "It should still be blue.");
    }
}
