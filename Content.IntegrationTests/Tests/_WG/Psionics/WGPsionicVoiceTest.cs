#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hush;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Throw Voice: what a psion says out loud comes from somewhere else for a while, and it is still them saying it.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicVoiceSystem))]
public sealed class WGPsionicVoiceTest
{
    private const string Discipline = "WGPsionicHush";

    [Test]
    public async Task WordsComeFromWhereTheVoiceWasThrown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var chat = server.System<ChatSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var transform = server.System<SharedTransformSystem>();
        var observer = server.System<WGChatStyleObserver>();
        var at = new Vector2(700f, 700f);
        var spot = new EntityCoordinates(map.MapUid, at + new Vector2(8f, 0f));
        var said = new List<(EntityUid Source, string Name, string Words, Vector2 At)>();
        var mob = EntityUid.Invalid;

        void Say(string words, InGameICChatType type = InGameICChatType.Speak)
        {
            said.Clear();
            chat.TrySendInGameICMessage(mob, words, type, ChatTransmitRange.Normal);
        }

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            observer.Spoke = ev => said.Add((ev.Source, entMan.GetComponent<MetaDataComponent>(ev.Source).EntityName, ev.Message,
                transform.GetWorldPosition(ev.Source)));
            mob = entMan.Spawn("MobHuman", new MapCoordinates(at, map.MapId));
            var ent = psionics.MakePsion(mob, 2, Discipline)!.Value;
            psionics.SetHolds(ent, 1);
            var name = entMan.GetComponent<MetaDataComponent>(mob).EntityName;

            Assert.That(psionics.TryCast(ent, "WGPsionicThrowVoice", null, spot), "a spot in plain sight was refused.");
            Assert.That(ent.Comp.Holds, Is.Zero);

            Say("over here");
            Assert.That(said, Has.Count.EqualTo(1), "the words were said twice, or not at all.");
            Assert.That(said[0].Source, Is.Not.EqualTo(mob), "the words came out of their own mouth.");
            Assert.That(said[0].At, Is.EqualTo(at + new Vector2(8f, 0f)), "the words came from somewhere else.");
            Assert.That(said[0].Name, Is.EqualTo(name), "it isn't their voice.");
            Assert.That(said[0].Words, Is.EqualTo("Over here."));

            Say("not there", InGameICChatType.Whisper);
            Assert.That(said.Single().Source, Is.EqualTo(mob), "a whisper was thrown.");

            // Nothing sounds inside a silence, wherever the mouth is.
            var silence = server.System<WGPsionicSilenceSystem>()
                .Raise("WGPsionicStillwaterField", transform.ToMapCoordinates(spot), TimeSpan.FromSeconds(60), null, Color.White);
            Say("can you hear me");
            Assert.That(said, Is.Empty, "a voice came out of a silence.");
            entMan.DeleteEntity(silence!.Value);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPsionicVoiceComponent>(), Is.Zero, "the voice outlived its twenty seconds.");
            Say("back again");
            Assert.That(said.Single().Source, Is.EqualTo(mob), "their voice never came back.");
            observer.Spoke = null;
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Twelve tiles is further than a voice carries, and a psion still hears themself. The words look the same in the chat as
    /// from their own mouth, or everybody would know.
    /// </summary>
    [Test]
    public async Task APsionHearsWhatTheySaidAcrossTheRoom()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
        var mob = EntityUid.Invalid;

        async Task<ChatMessage> Say(string words)
        {
            var start = history.Count;
            await server.WaitPost(() => server.System<ChatSystem>()
                .TrySendInGameICMessage(mob, words, InGameICChatType.Speak, ChatTransmitRange.Normal, player: session));
            await pair.RunTicksSync(20);

            ChatMessage? line = null;
            await pair.Client.WaitPost(() =>
                line = history.Skip(start).Select(entry => entry.Msg).SingleOrDefault(msg => msg.Channel == ChatChannel.Local));
            Assert.That(line, Is.Not.Null, "a psion didn't hear their own voice.");
            return line!;
        }

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            minds.WipeMind(session.ContentData()?.Mind);
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, mob);
        });
        await pair.RunTicksSync(10);
        var said = await Say("anybody there");

        await server.WaitAssertion(() =>
        {
            var ent = psionics.MakePsion(mob, 2, Discipline)!.Value;
            psionics.SetHolds(ent, 1);
            Assert.That(psionics.TryCast(ent, "WGPsionicThrowVoice", null, map.GridCoords.Offset(new Vector2(12f, 0f))));
        });
        await pair.RunTicksSync(10);
        var thrown = await Say("anybody there");

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(thrown.Message, Is.EqualTo("Anybody there."));
            Assert.That(thrown.WrappedMessage, Is.EqualTo(said.WrappedMessage), "the words look thrown.");
            var source = pair.Client.EntMan.GetEntity(thrown.SenderEntity);
            Assert.That(pair.Client.EntMan.EntityExists(source), "there is nothing there to show the words over.");
            Assert.That(source, Is.Not.EqualTo(pair.Client.Session!.AttachedEntity));
        });

        await pair.CleanReturnAsync();
    }
}
