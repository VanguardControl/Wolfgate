using System;
using Content.Server._WG.Cathedral.Strange;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.Tests._WG.Cathedral;

[TestFixture]
[TestOf(typeof(WGCrewVoices))]
public sealed class WGCrewVoicesTest
{
    private const string Supper = "Late Supper", Tide = "Ebb Tide";

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    /// <summary>Two crews who talk at the same time are two crews: each is answered, once three of its own have spoken.</summary>
    [Test]
    public void EachCrewByItself()
    {
        var voices = new WGCrewVoices();
        Assert.That(voices.Speak(Supper, new EntityUid(1), At(0)), Is.False);
        Assert.That(voices.Speak(Tide, new EntityUid(11), At(1)), Is.False);
        Assert.That(voices.Speak(Supper, new EntityUid(2), At(2)), Is.False);
        Assert.That(voices.Speak(Tide, new EntityUid(12), At(3)), Is.False);
        Assert.That(voices.Speak(Supper, new EntityUid(3), At(4)), Is.True, "Nobody answers while another crew talks.");
        Assert.That(voices.Answer(Supper, At(4)), Is.EqualTo(new[] { new EntityUid(1), new EntityUid(2), new EntityUid(3) }));
        Assert.That(voices.Speak(Tide, new EntityUid(13), At(5)), Is.True, "One crew's answer was another's as well.");
    }

    /// <summary>It takes three different people within half a minute.</summary>
    [Test]
    public void ThreeOfThem()
    {
        var voices = new WGCrewVoices();
        voices.Speak(Supper, new EntityUid(1), At(0));
        voices.Speak(Supper, new EntityUid(2), At(5));
        Assert.That(voices.Speak(Supper, new EntityUid(2), At(6)), Is.False, "One of them counts twice.");
        Assert.That(voices.Speak(Supper, new EntityUid(3), At(31)), Is.False, "The first of them spoke too long ago.");
        Assert.That(voices.Speak(Supper, new EntityUid(1), At(33)), Is.True);
    }

    /// <summary>Not again for ten minutes, however much they talk.</summary>
    [Test]
    public void OnceInAWhile()
    {
        var voices = new WGCrewVoices();
        for (var i = 1; i <= WGCrewVoices.Voices; i++)
        {
            voices.Speak(Supper, new EntityUid(i), At(i));
        }

        voices.Answer(Supper, At(3));
        var again = WGCrewVoices.Again.TotalSeconds;
        for (var second = 4; second < again; second++)
        {
            Assert.That(voices.Speak(Supper, new EntityUid(second % 3 + 1), At(second)), Is.False, $"Again after {second} s.");
        }

        Assert.That(voices.Speak(Supper, new EntityUid(1), At(again + 3)), Is.True);
    }
}
