using Content.Server._WG.Cathedral.World;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>What the Shard does about a crowd, by how many there are. An ordinary evening is as it always was.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCrowd))]
public sealed class WGCathedralCrowdTest
{
    [TestCase(-1, 1, 0, 1, 12)]
    [TestCase(0, 1, 0, 1, 12)]
    [TestCase(25, 1, 0, 1, 12)]
    [TestCase(30, 1, 0, 2, 12)]
    [TestCase(31, 1, 1, 2, 12)]
    [TestCase(49, 1, 1, 2, 15)]
    [TestCase(50, 2, 2, 2, 16)]
    [TestCase(60, 2, 2, 3, 18)]
    [TestCase(100, 3, 4, 4, 26)]
    [TestCase(150, 4, 6, 6, 36)]
    [TestCase(175, 4, 6, 7, 41)]
    public void HowMany(int people, int strokes, int squads, int gangs, int risen)
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCathedralCrowd.Strokes(people), Is.EqualTo(strokes));
            Assert.That(WGCathedralCrowd.Squads(people), Is.EqualTo(squads));
            Assert.That(WGCathedralCrowd.Gangs(people), Is.EqualTo(gangs));
            Assert.That(WGCathedralCrowd.Risen(people), Is.EqualTo(risen));
        });
    }
}
