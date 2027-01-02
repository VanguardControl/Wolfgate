using System.Collections.Generic;
using Content.Shared._WG.Drydock;
using NUnit.Framework;

namespace Content.Tests._WG.Drydock;

/// <summary>An order for several refit lines survives being written as a refit id.</summary>
[TestFixture]
[TestOf(typeof(WGRefitBundle))]
public sealed class WGRefitBundleTest
{
    [Test]
    public void ReadsWhatItWrites()
    {
        var picks = new List<(string, int)> { ("WGRefitThrusters", 3), (WGRefitSideOrder.Key("WGRefitDurasteel", WGRefitSide.Left), 1) };

        Assert.That(WGRefitBundle.TryParse(WGRefitBundle.Key(picks, 125_000), out var quoted, out var read), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(quoted, Is.EqualTo(125_000));
            Assert.That(read, Is.EqualTo(picks));
        });
    }

    [TestCase("")]
    [TestCase("WGRefitThrusters")]
    [TestCase("wg-all:")]
    [TestCase("wg-all:5:")]
    [TestCase("wg-all:-5:WGRefitThrusters#1")]
    [TestCase("wg-all:5:WGRefitThrusters")]
    [TestCase("wg-all:5:WGRefitThrusters#-1")]
    [TestCase("wg-all:5:#1")]
    public void RefusesAnythingElse(string key)
    {
        Assert.That(WGRefitBundle.TryParse(key, out _, out _), Is.False);
    }

    [Test]
    public void RefusesTooManyLines()
    {
        var picks = new List<(string, int)>();
        for (var i = 0; i <= WGRefitBundle.MaxLines; i++)
        {
            picks.Add(("Line", 1));
        }

        Assert.That(WGRefitBundle.TryParse(WGRefitBundle.Key(picks), out _, out _), Is.False);
    }
}
