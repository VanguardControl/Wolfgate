using Content.Shared._WG.VerbHotkeys;
using Content.Shared.Verbs;
using NUnit.Framework;

namespace Content.Tests._WG.VerbHotkeys;

/// <summary>Verb slots survive saving, and a name finds its verb before a longer one that starts with it.</summary>
[TestFixture]
[TestOf(typeof(WGVerbHotkeys))]
public sealed class WGVerbHotkeysTest
{
    [Test]
    public void SlotsRoundTrip()
    {
        Assert.That(WGVerbHotkeys.Parse(string.Empty), Is.EqualTo(new[] { "", "", "", "" }));

        var names = new[] { "Strip", "", "Pick up", "" };
        Assert.That(WGVerbHotkeys.Parse(WGVerbHotkeys.Format(names)), Is.EqualTo(names));
    }

    [Test]
    public void FindsTheNamedVerb()
    {
        var longer = new Verb { Text = "Eject magazine" };
        var exact = new Verb { Text = "Eject" };
        var other = new Verb { Text = "Ejector seat" };

        Assert.That(WGVerbHotkeys.Find(new[] { longer, exact }, "eject"), Is.SameAs(exact));
        Assert.That(WGVerbHotkeys.Find(new[] { other, longer }, "eject"), Is.SameAs(longer));
        Assert.That(WGVerbHotkeys.Find(new[] { other }, "eject"), Is.Null);
        Assert.That(WGVerbHotkeys.Find(new[] { exact }, string.Empty), Is.Null);
    }
}
