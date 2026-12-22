using Content.Shared._WG.CrewTalk;
using NUnit.Framework;

namespace Content.Tests._WG.CrewTalk;

/// <summary>An exchange stops a player who isn't answered, and ends at its length or when the host stops it.</summary>
[TestFixture]
[TestOf(typeof(WGCrewTalk))]
public sealed class WGCrewTalkTest
{
    [Test]
    public void AskingWaitsForAnAnswer()
    {
        var talk = new WGCrewTalk();
        for (var i = 0; i < WGCrewTalk.MaximumUnanswered; i++)
            Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Unanswered));

        Assert.That(talk.Answer(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.None));
    }

    [Test]
    public void ExchangesEnd()
    {
        var talk = new WGCrewTalk();
        for (var i = 0; i < WGCrewTalk.MaximumLines; i++)
            Assert.That(talk.Answer(), Is.EqualTo(WGCrewTalkRefusal.None));
        Assert.That(talk.Ask(), Is.EqualTo(WGCrewTalkRefusal.Full));

        var stopped = new WGCrewTalk();
        stopped.Ask();
        stopped.Stop();
        Assert.That(stopped.Ask(), Is.EqualTo(WGCrewTalkRefusal.Stopped));
        Assert.That(stopped.Answer(), Is.EqualTo(WGCrewTalkRefusal.Stopped));
        Assert.That(stopped.Unanswered, Is.Zero, "A stopped exchange isn't one the player waits on.");
    }
}
