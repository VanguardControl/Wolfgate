#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatPortraits;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Headshot;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.ChatPortraits;
using Content.Shared.Chat;
using Content.Shared.Inventory;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatPortraits;

/// <summary>
/// A line carries the speaker's headshot only to a listener who asked for headshots and could see this one by examining
/// the speaker, players can't type one into a line, and staff can take one back.
/// </summary>
[TestFixture]
[TestOf(typeof(HeadshotSystem))]
public sealed class WGChatPortraitTest
{
    private const string Hash = "0123456789ABCDEF";
    private const int MaxWaitTicks = 60;

    [Test]
    public async Task OnlyAPlainlyVisibleSpeakerHasAHeadshot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));

        var off = await Say(pair, speaker, "Copper kettle", InGameICChatType.Speak);
        Assert.That(off.WgPortrait, Is.Null, "The option is off until a player turns it on.");

        await SetEnabled(pair, true);
        foreach (var (text, type) in new[]
                 {
                     ("Marble staircase", InGameICChatType.Speak),
                     ("Velvet curtain", InGameICChatType.Whisper),
                     ("waves a lantern", InGameICChatType.Emote),
                     ("points and says \"Granite\"", InGameICChatType.Emote),
                 })
        {
            var line = await Say(pair, speaker, text, type);
            Assert.That(line.WgPortrait, Is.EqualTo(Hash), $"A bare face up close, by {type}: {line.WrappedMessage}");
        }

        await server.WaitPost(() =>
        {
            var voice = entMan.AddComponent<VoiceOverrideComponent>(speaker);
            voice.NameOverride = "Somebody Else";
        });
        var hidden = await Say(pair, speaker, "Silver compass", InGameICChatType.Speak);
        Assert.That(hidden.WgPortrait, Is.Null, "A hidden voice must not come with the speaker's face.");
        hidden = await Say(pair, speaker, "Paper lantern", InGameICChatType.Whisper);
        Assert.That(hidden.WgPortrait, Is.Null, "A hidden voice must not come with the speaker's face in a whisper.");

        await server.WaitPost(() =>
        {
            entMan.RemoveComponent<VoiceOverrideComponent>(speaker);
            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", player.Map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(speaker, mask, "mask", silent: true, force: true));
        });
        await pair.RunTicksSync(5);
        foreach (var (text, type) in new[]
                 {
                     ("Wooden bridge", InGameICChatType.Speak),
                     ("Frozen harbour", InGameICChatType.Whisper),
                     ("shrugs slowly", InGameICChatType.Emote),
                 })
        {
            var line = await Say(pair, speaker, text, type);
            Assert.That(line.WgPortrait, Is.Null, $"A masked speaker, by {type}: {line.WrappedMessage}");
        }

        await SetEnabled(pair, false);
        await pair.CleanReturnAsync();
    }

    /// <summary>The same limits as an examine: up close, in view, and under the name the headshot belongs to.</summary>
    [Test]
    public async Task ChatShowsNoMoreThanAnExamine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));

        await server.WaitAssertion(() =>
        {
            var headshots = entMan.System<HeadshotSystem>();
            var transform = entMan.System<SharedTransformSystem>();
            var meta = entMan.System<MetaDataSystem>();
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(6f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "too far away to examine closely");

            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(1f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            meta.SetEntityName(speaker, "Scrambled Name");
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "a new name isn't tied to the old face");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHeadshotStaffRemoveLeavesTheChat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));
        await SetEnabled(pair, true);

        var line = await Say(pair, speaker, "Amber window", InGameICChatType.Speak);
        Assert.That(line.WgPortrait, Is.EqualTo(Hash));

        await server.WaitPost(() =>
            entMan.System<HeadshotSystem>().RemoveHeadshots((speaker, entMan.GetComponent<HeadshotComponent>(speaker))));
        for (var i = 0; i < MaxWaitTicks && line.WgPortrait != null; i++)
            await pair.RunTicksSync(1);

        Assert.That(line.WgPortrait, Is.Null, "The line still has the headshot staff removed.");

        await SetEnabled(pair, false);
        await pair.CleanReturnAsync();
    }

    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public void ATypedTagIsText(bool italic)
    {
        var safe = ChatSystem.WgSafeSpeech($"[{WGChatPortraitTag.TagName}=\"{Hash}\"/] hello", italic);
        var parsed = FormattedMessage.FromMarkupOrThrow(safe);

        Assert.That(parsed.Nodes.Any(node => node.Name == WGChatPortraitTag.TagName), Is.False,
            "A typed headshot tag must stay text.");
    }

    /// <summary>The picture's square is in the line before the picture is, and no taller than a line of text.</summary>
    [Test]
    public async Task TheHeadshotFitsALineOfText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            var log = new OutputPanel();
            ui.StateRoot.AddChild(log);
            log.ForceRunStyleUpdate();
            try
            {
                var line = new FormattedMessage();
                WGChatPortraitTag.Add(line, Hash);
                line.AddText("hello");
                log.AddMessage(line, tagsAllowed: null);

                var portrait = log.Children.OfType<WGChatPortrait>().Single();
                portrait.Measure(new Vector2(500, 500));
                var font = log.TryGetStyleProperty<Font>("font", out var styled) ? styled : ui.ThemeDefaults.DefaultFont;
                Assert.Multiple(() =>
                {
                    Assert.That(portrait.DesiredSize.X, Is.GreaterThan(0));
                    Assert.That(portrait.DesiredPixelSize.Y, Is.GreaterThan(0).And.LessThanOrEqualTo(font.GetLineHeight(log.UIScale)));
                });
            }
            finally
            {
                log.Orphan();
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A second person beside the player, with a loaded headshot.</summary>
    private static async Task<EntityUid> SpawnSpeaker(TestPair pair, ConsentTestPlayer player, Vector2 offset)
    {
        var entMan = pair.Server.EntMan;
        EntityUid speaker = default;
        await pair.Server.WaitPost(() =>
        {
            speaker = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, player.Map.GridCoords.Offset(offset));
            var headshot = entMan.AddComponent<HeadshotComponent>(speaker);
#pragma warning disable RA0002
            headshot.SpawnName = entMan.GetComponent<MetaDataComponent>(speaker).EntityName;
            headshot.Hash = Hash;
#pragma warning restore RA0002
        });

        // The name others see is worked out on the next tick.
        await pair.RunTicksSync(5);
        return speaker;
    }

    private static async Task SetEnabled(TestPair pair, bool enabled)
    {
        await pair.Client.WaitPost(() =>
            pair.Client.ResolveDependency<IConfigurationManager>().SetCVar(WGChatPortraitCVars.Enabled, enabled));
        await pair.RunTicksSync(10);
    }

    /// <summary>Has the speaker say something, and returns the line the client got.</summary>
    private static async Task<ChatMessage> Say(TestPair pair, EntityUid speaker, string text, InGameICChatType type)
    {
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var word = text.Split(' ')[0];
        var before = chat.History.Count;
        await pair.Server.WaitPost(() =>
            pair.Server.System<ChatSystem>().TrySendInGameICMessage(speaker, text, type, ChatTransmitRange.Normal));

        for (var i = 0; i < MaxWaitTicks; i++)
        {
            await pair.RunTicksSync(1);
            if (chat.History.Skip(before).Select(entry => entry.Msg).FirstOrDefault(msg => msg.WrappedMessage.Contains(word)) is { } line)
                return line;
        }

        Assert.Fail($"The client never got \"{text}\" ({type}).");
        return default!;
    }
}
