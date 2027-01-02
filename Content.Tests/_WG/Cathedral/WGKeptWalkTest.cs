using System.Numerics;
using Content.Server._WG.Cathedral.Strange;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

[TestFixture]
[TestOf(typeof(WGKeptWalk))]
public sealed class WGKeptWalkTest
{
    private static WGKeptWalk Line(int tiles, WGWalkEnd end = WGWalkEnd.Nothing)
    {
        var walk = new WGKeptWalk("Somebody") { End = end };
        for (var x = 0; x <= tiles; x++)
        {
            walk.Note(new Vector2(x, 0f), Vector2.UnitX, 1f);
        }

        return walk;
    }

    /// <summary>A place every three tiles, and as long at one of them as they stood there.</summary>
    [Test]
    public void ItKeepsTheWay()
    {
        var walk = Line(30);
        Assert.That(walk.Steps, Has.Count.EqualTo(11));
        Assert.That(walk.Length, Is.EqualTo(30f).Within(0.01f));
        for (var i = 0; i < 20; i++)
        {
            Assert.That(walk.Note(new Vector2(30.5f, 0f), Vector2.UnitY, 1f), Is.True);
        }

        Assert.That(walk.Steps[^1].Stood, Is.EqualTo(20f).Within(0.01f));
        Assert.That(walk.Steps[^1].Facing, Is.EqualTo(Vector2.UnitY));
        Assert.That(walk.Note(new Vector2(60f, 0f), Vector2.UnitX, 1f), Is.False, "Nobody walked that.");
    }

    /// <summary>The one in front goes at the pace of a procession, stands where they stood, and goes on.</summary>
    [Test]
    public void ItIsWalkedAgain()
    {
        var walk = Line(30);
        walk.Steps[5].Stood = 12f;
        Assert.That(walk.After(2.0).Along, Is.EqualTo(5f).Within(0.01f));
        Assert.That(walk.After(2.0).Standing, Is.Null);
        var (along, step, standing) = walk.After(6.0 + 4.0);
        Assert.That(along, Is.EqualTo(15f).Within(0.01f));
        Assert.That(step, Is.EqualTo(5));
        Assert.That(standing, Is.EqualTo(4f).Within(0.01f));
        Assert.That(walk.After(6.0 + 12.0 + 2.0).Along, Is.EqualTo(20f).Within(0.01f));
        Assert.That(walk.Seconds(), Is.EqualTo(24f).Within(0.01f));
        Assert.That(walk.After(100.0).Along, Is.EqualTo(30f).Within(0.01f));

        var (at, way) = walk.Place(7f);
        Assert.That((at - new Vector2(7f, 0f)).Length(), Is.LessThan(0.01f));
        Assert.That(way, Is.EqualTo(Vector2.UnitX));
        // Those behind the first stand in a line before they have set out.
        Assert.That((walk.Place(-2.8f).At - new Vector2(-2.8f, 0f)).Length(), Is.LessThan(0.01f));
    }

    /// <summary>They go round what was gone round, and not in the rounds that somebody made while they waited.</summary>
    [Test]
    public void ItGoesRoundThings()
    {
        var walk = new WGKeptWalk("Somebody");
        Vector2[] way = [new(0f, 0f), new(0f, 1f), new(0f, 2f), new(1f, 2f), new(1f, 1f), new(0f, 1f), new(0f, 2f), new(1f, 2f), new(2f, 2f), new(2f, 1f), new(3f, 0f)];
        foreach (var at in way)
        {
            walk.Note(at, Vector2.UnitX, 0.25f);
        }

        Assert.That(walk.Steps, Has.Count.EqualTo(2));
        Assert.That(walk.Steps[1].By, Is.EqualTo(new Vector2[] { new(0f, 1f), new(0f, 2f), new(1f, 2f), new(2f, 2f), new(2f, 1f) }));
        Assert.That((walk.Place(3f).At - new Vector2(1f, 2f)).Length(), Is.LessThan(0.01f));
        Assert.That(walk.Length, Is.EqualTo(5f + System.MathF.Sqrt(2f)).Within(0.01f));

        // It ends where they do.
        walk.Close(new Vector2(4f, 0f), Vector2.UnitX);
        Assert.That(walk.Steps, Has.Count.EqualTo(3));
        Assert.That(walk.Length, Is.EqualTo(6f + System.MathF.Sqrt(2f)).Within(0.01f));
    }

    /// <summary>A death is kept before anything else, then a chapel, then a relic, then the longest.</summary>
    [Test]
    public void TheOneThatIsKept()
    {
        Assert.That(WGKeptWalk.Best([Line(20, WGWalkEnd.Died)]), Is.Null, "It is hardly a walk.");
        var (died, chapel, relic, longest, shorter) = (Line(45, WGWalkEnd.Died), Line(60, WGWalkEnd.ChangedChapel), Line(80, WGWalkEnd.TookRelic), Line(200), Line(100));
        Assert.That(WGKeptWalk.Best([longest, relic, chapel, died]), Is.SameAs(died));
        Assert.That(WGKeptWalk.Best([longest, relic, chapel]), Is.SameAs(chapel));
        Assert.That(WGKeptWalk.Best([longest, relic]), Is.SameAs(relic));
        Assert.That(WGKeptWalk.Best([shorter, longest]), Is.SameAs(longest));
    }
}
