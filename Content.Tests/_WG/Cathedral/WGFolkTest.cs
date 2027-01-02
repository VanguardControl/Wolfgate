using System.Numerics;
using Content.Shared._WG.Cathedral.People;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>Who is who among the folk of the Shard, and how they sit.</summary>
[TestFixture]
[TestOf(typeof(WGFolk))]
public sealed class WGFolkTest
{
    [Test]
    public void NobodyIsBesideThemselves()
    {
        for (var x = -10; x <= 10; x++)
        {
            for (var y = -10; y <= 10; y++)
            {
                var who = WGFolk.At(new Vector2i(x, y), 48);
                Assert.That(who, Is.InRange(0, 47));
                for (var dx = -3; dx <= 3; dx++)
                {
                    for (var dy = -3; dy <= 3; dy++)
                    {
                        if (dx != 0 || dy != 0)
                            Assert.That(WGFolk.At(new Vector2i(x + dx, y + dy), 48), Is.Not.EqualTo(who), $"{x},{y} and {x + dx},{y + dy}");
                    }
                }
            }
        }
    }

    /// <summary>Under the back of the seat only if it is turned away, and always toward where it faces.</summary>
    [TestCase(Direction.North, true, false)]
    [TestCase(Direction.South, false, true)]
    [TestCase(Direction.East, false, true)]
    [TestCase(Direction.West, false, true)]
    public void TheySitAsTheirSeatFaces(Direction faces, bool under, bool feet)
    {
        var look = WGFolk.Seated(faces);
        Assert.That((look.Under, look.Feet), Is.EqualTo((under, feet)));
        Assert.That(Vector2.Dot(look.Offset, faces.ToVec()), Is.GreaterThan(0f));
        // Only those whose legs are hidden can be taller than others.
        Assert.That(WGFolk.Seated(faces, 2).Offset - look.Offset, Is.EqualTo(under ? new Vector2(0f, 2f / 32f) : Vector2.Zero));
    }

    [Test]
    public void AnyNumberIsSomebody()
    {
        Assert.That((WGFolk.Of(-1, 48), WGFolk.Of(48, 48), WGFolk.Of(100, 48), WGFolk.Of(5, 0)), Is.EqualTo((47, 0, 4, 0)));
        Assert.That(WGFolk.Late(7), Is.InRange(0f, 1f));
    }
}
