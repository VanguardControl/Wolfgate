#nullable enable
using System.Linq;
using Content.Server._WG.RaceSkrell.LastThoughts;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>What the dead said and heard is kept short, without names, and heard once.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellLastThoughtsSystem))]
public sealed class LastThoughtsTest
{
    [Test]
    public async Task OnlyWhatWasSaidNearThemIsLeft()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var chat = entMan.System<ChatSystem>();
        var life = entMan.System<WolfmedLifeSystem>();
        var reader = entMan.System<WGSkrellLastThoughtsSystem>();
        var player = await server.AddDummySession("victim");

        EntityUid skrell = default, victim = default, speaker = default;
        await server.WaitAssertion(() =>
        {
            victim = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            speaker = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 7, 1);
            server.PlayerMan.SetAttachedEntity(player, victim);

            Say(speaker, "nobody listens yet");
            Assert.That(reader.HeldLines, Is.Zero, "lines are kept with no Skrell about");

            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            for (var i = 0; i < 6; i++)
            {
                Say(speaker, $"number {i}");
            }

            chat.TrySendInGameICMessage(speaker, "a secret", InGameICChatType.Whisper, ChatTransmitRange.Normal);
            Say(victim, "help me");
            Assert.That(life.Kill(victim), Is.True);

            var lines = entMan.GetComponent<WGSkrellLastThoughtsComponent>(victim).Lines;
            Assert.That(lines, Has.Count.EqualTo(5));
            Assert.That(lines.Any(line => line.Text!.Contains("secret", StringComparison.OrdinalIgnoreCase)), Is.False, "a whisper out of earshot");
            Assert.That(lines[^1].Voice, Is.EqualTo(WGVoiceKind.Own));
            Assert.That(lines.Take(4).All(line => line.Voice != WGVoiceKind.Own), Is.True);

            Assert.That(reader.TryListen((skrell, entMan.GetComponent<WGSkrellThoughtReaderComponent>(skrell)), victim), Is.True);
        });
        await pair.RunSeconds(16f);

        await server.WaitAssertion(() =>
        {
            var thoughts = entMan.GetComponent<WGSkrellLastThoughtsComponent>(victim);
            Assert.That(thoughts.Read, Is.True, "nothing was heard");
            Assert.That(thoughts.Lines, Is.Empty, "the lines stay after they were heard");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(498f).Within(3f));
            server.PlayerMan.SetAttachedEntity(player, null);
        });
        await pair.CleanReturnAsync();
        return;

        void Say(EntityUid who, string words)
        {
            chat.TrySendInGameICMessage(who, words, InGameICChatType.Speak, ChatTransmitRange.Normal);
        }
    }

    [Test]
    public async Task WhoeverPlaysDeadKeepsTheirThoughts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid skrell = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            var reader = (skrell, entMan.GetComponent<WGSkrellThoughtReaderComponent>(skrell));
            var thoughts = entMan.System<WGSkrellLastThoughtsSystem>();
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(thoughts.TryListen(reader, human), Is.False, "someone on their feet was listened to");

            // Down but alive: the Skrell finds out only by listening, and pays nothing.
            entMan.System<Content.Shared.Standing.StandingStateSystem>().Down(human);
            Assert.That(thoughts.TryListen(reader, human), Is.True, "it gives away that they live");
        });
        await pair.RunSeconds(16f);

        await server.WaitAssertion(() => Assert.That(SkrellTestKit.Water(entMan, skrell), Is.GreaterThan(590f)));
        await pair.CleanReturnAsync();
    }
}
