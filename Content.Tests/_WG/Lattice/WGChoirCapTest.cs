using Content.Server._WG.Lattice;
using NUnit.Framework;

namespace Content.Tests._WG.Lattice;

/// <summary>The Choir's size follows how many players have a body.</summary>
[TestFixture]
public sealed class WGChoirCapTest
{
    [TestCase(0, 3)]
    [TestCase(15, 3)]
    [TestCase(39, 3)]
    [TestCase(40, 4)]
    [TestCase(100, 10)]
    [TestCase(175, 17)]
    [TestCase(200, 20)]
    [TestCase(400, 20)]
    public void GrowsWithTheServer(int players, int members)
    {
        Assert.That(WGChoirSystem.Cap(players, 20), Is.EqualTo(members));
    }

    /// <summary>A server that sets a lower most keeps to it, even below the usual fewest.</summary>
    [TestCase(175, 5, 5)]
    [TestCase(15, 1, 1)]
    [TestCase(175, 0, 0)]
    public void NeverPassesTheMost(int players, int most, int members)
    {
        Assert.That(WGChoirSystem.Cap(players, most), Is.EqualTo(members));
    }
}
