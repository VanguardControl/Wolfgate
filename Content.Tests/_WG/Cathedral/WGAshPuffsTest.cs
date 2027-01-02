using System;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Cathedral.Laws;
using NUnit.Framework;
using Robust.Shared.Map;

namespace Content.Tests._WG.Cathedral;

/// <summary>How much ash a fight raises: enough to say where it is, and never so much that nobody sees it.</summary>
[TestFixture]
[TestOf(typeof(WGAshPuffs))]
public sealed class WGAshPuffsTest
{
    private static readonly Vector2 Half = new(10f, 7f);
    private static readonly MapId Map = new(1);

    private static MapCoordinates At(float x, float y) => new(x, y, Map);

    private static Vector2 Show(MapCoordinates at) => WGAshPuffs.Show(at.Position, Half, out _);

    /// <summary>However long a fight goes on, each side of it is one puff, and only the first shot raises more than a low haze.</summary>
    [Test]
    public void AFightDoesNotPileUp()
    {
        var ash = new WGAshPuffs();
        for (var tick = 0; tick < 100; tick++)
        {
            var now = TimeSpan.FromSeconds(tick * 0.1);
            ash.Jump(At(0f, 0f), 2f, false, now, Show);
            ash.Jump(At(40f, tick % 5), 2f, false, now, Show);
            Assert.That(ash.Up, Has.Count.LessThanOrEqualTo(2), $"{tick}");
            Assert.That(ash.Up.Count(puff => !puff.Low), Is.EqualTo(tick <= 10 ? 2 : 0), $"{tick}");
        }
    }

    /// <summary>A shot from a side that has been quiet is news, and so is one from elsewhere while the first goes on.</summary>
    [Test]
    public void AnotherSideIsNews()
    {
        var ash = new WGAshPuffs();
        ash.Jump(At(40f, 0f), 2f, false, TimeSpan.Zero, Show);
        ash.Jump(At(40f, 3f), 2f, false, TimeSpan.FromSeconds(2), Show);
        Assert.That(ash.Up.Single().Low, Is.True, "The second shot from there is as much of a surprise as the first.");

        ash.Jump(At(-40f, 0f), 2f, false, TimeSpan.FromSeconds(2), Show);
        Assert.That(ash.Up.Count(puff => !puff.Low), Is.EqualTo(1), "Nobody is shown that it comes from the other side as well.");

        ash.Jump(At(40f, 0f), 2f, false, TimeSpan.FromSeconds(3 + WGAshPuffs.News), Show);
        Assert.That(ash.Up.Single().Low, Is.False, "After a while of quiet the next shot is no news.");
    }

    /// <summary>Staves that tap are seen each time, wherever there was a shot.</summary>
    [Test]
    public void StavesAreSeenEveryTime()
    {
        var ash = new WGAshPuffs();
        for (var tap = 0; tap < 5; tap++)
        {
            ash.Jump(At(20f, 0f), 1f, false, TimeSpan.FromSeconds(tap * 2), Show);
            Assert.That(ash.Up.Single(), Is.EqualTo(new WGAshPuffs.Puff(At(20f, 0f), 1f, false, TimeSpan.FromSeconds(tap * 2))));
        }
    }

    [TestCase(3f, 4f, 3f, 4f, false)]
    [TestCase(40f, 0f, 10f, 0f, true)]
    [TestCase(-20f, 14f, -10f, 7f, true)]
    [TestCase(5f, -70f, 0.5f, -7f, true)]
    public void AtTheEdge(float x, float y, float left, float up, bool past)
    {
        var at = WGAshPuffs.Show(new Vector2(x, y), Half, out var isPast);
        Assert.That((at - new Vector2(left, up)).Length(), Is.LessThan(0.001f));
        Assert.That(isPast, Is.EqualTo(past));
    }
}
