using Content.Client._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Laws;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>The ash at the edge of the world hides the step to the far side: it is closest where the step is, and opens slowly after it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralEdgeOverlay))]
public sealed class WGCathedralEdgeTest
{
    /// <summary>What a runner and the fastest vehicle do in a second, and how far ahead a slow connection shows them, in seconds.</summary>
    private const float Runner = 4.5f, Vehicle = 11f, Ahead = 0.55f;

    [Test]
    public void ItIsClosestWhereOneGoesOver()
    {
        Assert.That(WGCathedralEdgeOverlay.Closest, Is.EqualTo(WGNoEdgeSystem.Over));
        Assert.That(WGCathedralEdgeOverlay.Sight(WGCathedralEdgeOverlay.Wide, WGCathedralEdgeOverlay.Begins, 0f), Is.EqualTo(WGCathedralEdgeOverlay.Wide));
        Assert.That(WGCathedralEdgeOverlay.Sight(WGCathedralEdgeOverlay.Wide, WGNoEdgeSystem.Over, 0f), Is.EqualTo(WGCathedralEdgeOverlay.Tight));
        Assert.That(WGCathedralEdgeOverlay.Sight(WGCathedralEdgeOverlay.Wide, 0f, 0f), Is.EqualTo(WGCathedralEdgeOverlay.Tight));
    }

    /// <summary>The first frame on the far side shows no more than the last one before it, and it is a second before anybody sees far.</summary>
    [TestCase(Runner)]
    [TestCase(Vehicle)]
    public void ItOpensSlowlyOnTheFarSide(float speed)
    {
        const float frame = 1f / 60f;
        var left = WGNoEdgeSystem.In + speed * Ahead;
        var sight = WGCathedralEdgeOverlay.Sight(WGCathedralEdgeOverlay.Tight, left, frame);
        Assert.That(sight, Is.LessThan(WGCathedralEdgeOverlay.Tight + 0.2f), "It opens in one frame.");
        for (var time = 0f; time < 1f; time += frame)
        {
            left += speed * frame;
            sight = WGCathedralEdgeOverlay.Sight(sight, left, frame);
        }

        Assert.That(sight, Is.InRange(5f, 8f));
        for (var time = 0f; time < 4f; time += frame)
        {
            left += speed * frame;
            sight = WGCathedralEdgeOverlay.Sight(sight, left, frame);
        }

        Assert.That(sight, Is.EqualTo(WGCathedralEdgeOverlay.Wide), "It never opens.");
    }
}
