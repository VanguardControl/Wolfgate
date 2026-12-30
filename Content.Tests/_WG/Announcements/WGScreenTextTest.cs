using System.Linq;
using System.Numerics;
using Content.Client._WG.Announcements;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Announcements;

/// <summary>Announcement text drawn over the game view wraps to it and stays inside it, centred.</summary>
[TestFixture]
[TestOf(typeof(WGScreenText))]
public sealed class WGScreenTextTest
{
    // Ten pixels a character, spaces included, as a font's advances count them.
    private static float Measure(string line) => line.Length * 10f;

    [Test]
    public void LongMessageFitsTheViewCentred()
    {
        var view = UIBox2.FromDimensions(new Vector2(40f, 0f), new Vector2(1000f, 700f));
        var message = string.Join(' ', Enumerable.Repeat("alpha bravo", 17));
        Assert.That(message, Has.Length.GreaterThan(200));

        var lines = WGScreenText.Wrap(message, view.Width * WGScreenText.MaxWidthShare, Measure);

        Assert.That(lines, Has.Count.GreaterThan(1));
        Assert.That(string.Join(' ', lines), Is.EqualTo(message), "only the spaces at the breaks go");
        Assert.Multiple(() =>
        {
            foreach (var line in lines)
            {
                var width = Measure(line);
                var left = WGScreenText.Left(view, width);
                Assert.That(width, Is.LessThanOrEqualTo(view.Width * WGScreenText.MaxWidthShare), line);
                Assert.That(left - view.Left, Is.EqualTo(view.Right - (left + width)).Within(0.01f), line);
            }
        });
    }

    [Test]
    public void AWordWiderThanTheViewIsBroken()
    {
        var lines = WGScreenText.Wrap(new string('a', 25), 100f, Measure);

        Assert.That(lines, Is.EqualTo(new[] { new string('a', 10), new string('a', 10), new string('a', 5) }));
    }

    [TestCase(0, 0, TestName = "NothingTypedStaysNothing")]
    [TestCase(12, 12, TestName = "HalfTypedStaysWhereItWas")]
    [TestCase(200, 198, TestName = "AllTypedStaysAllTyped")]
    [TestCase(199, 198, TestName = "NeverMoreThanThereIs")]
    public void WrappingAnewKeepsWhatIsTyped(int typed, int expected)
    {
        Assert.That(WGScreenText.Typed(typed, 200, 198), Is.EqualTo(expected), "letters typed of a text now 198 long");
    }
}
