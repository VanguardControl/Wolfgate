using Content.Server._WG.WorldBudget;
using NUnit.Framework;

namespace Content.Tests._WG.WorldBudget;

/// <summary>When something the server does only while it is busy comes on, and when it goes off.</summary>
[TestFixture]
[TestOf(typeof(WGLoadSwitch))]
public sealed class WGLoadSwitchTest
{
    private const float Limit = 24f;
    private const float Calm = 120f;

    [Test]
    public void ComesOnAtItsLimit()
    {
        var load = new WGLoadSwitch();
        Assert.That(load.Look(23.9f, Limit, 1f, Calm), Is.False);
        Assert.That(load.On, Is.False);

        Assert.That(load.Look(Limit, Limit, 1f, Calm), Is.True, "It didn't say that it came on.");
        Assert.That(load.On, Is.True);
        Assert.That(load.Look(30f, Limit, 1f, Calm), Is.False, "It said twice that it came on.");
    }

    [Test]
    public void GoesOffAfterAWhileWellBelow()
    {
        var load = new WGLoadSwitch();
        load.Look(30f, Limit, 1f, Calm);

        Look(load, 23f, 600);
        Assert.That(load.On, Is.True, "Just under the limit counted as calm.");

        Look(load, 20f, 119);
        Look(load, 23f, 1);
        Look(load, 20f, 119);
        Assert.That(load.On, Is.True, "A calm that was broken went on counting.");

        Assert.That(load.Look(20f, Limit, 1f, Calm), Is.True, "It didn't say that it went off.");
        Assert.That(load.On, Is.False);

        Look(load, 23f, 600);
        Assert.That(load.On, Is.False, "It came back on below its limit.");
    }

    [TestCase(0f)]
    [TestCase(-5f)]
    [TestCase(float.NaN)]
    public void WithoutALimitItIsOff(float limit)
    {
        var load = new WGLoadSwitch();
        load.Look(30f, Limit, 1f, Calm);

        Assert.That(load.Look(30f, limit, 1f, Calm), Is.True);
        Assert.That(load.On, Is.False);
        Assert.That(load.Look(500f, limit, 1f, Calm), Is.False);
        Assert.That(load.On, Is.False);
    }

    private static void Look(WGLoadSwitch load, float tickMs, int seconds)
    {
        for (var i = 0; i < seconds; i++)
            load.Look(tickMs, Limit, 1f, Calm);
    }
}
