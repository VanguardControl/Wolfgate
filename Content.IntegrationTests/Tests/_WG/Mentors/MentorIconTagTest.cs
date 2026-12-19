#nullable enable
using Content.Client._WG.Mentors;
using Content.Server._WG.Mentors;

namespace Content.IntegrationTests.Tests._WG.Mentors;

/// <summary>The server writes the mentor icon's tag by the name the client draws.</summary>
[TestFixture]
[TestOf(typeof(MentorIconTag))]
public sealed class MentorIconTagTest
{
    [Test]
    public void ServerAndClientNamesMatch()
    {
        Assert.That(MentorChatTag.TagName, Is.EqualTo(MentorIconTag.TagName));
    }
}
