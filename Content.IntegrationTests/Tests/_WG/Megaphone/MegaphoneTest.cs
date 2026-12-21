using Content.Server._WG.Megaphone;
using Content.Server._WG.Voice;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Shared._WG.Voice;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Megaphone;

/// <summary>A held megaphone amplifies one message, then recharges.</summary>
[TestFixture]
public sealed class MegaphoneTest
{
    [Test]
    public async Task HeldMegaphoneAmplifiesThenRecharges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var chat = entMan.System<ChatSystem>();
        var emag = entMan.System<EmagSystem>();

        EntityUid user = default, megaphone = default;
        WGMegaphoneComponent comp = default!;

        await server.WaitAssertion(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            megaphone = entMan.SpawnEntity("WGMegaphone", map.GridCoords);
            comp = entMan.GetComponent<WGMegaphoneComponent>(megaphone);

            // Not held: nothing is amplified.
            entMan.EventBus.RaiseEvent(EventSource.Local, new TransformSpeechEvent(user, "hello"));
            Assert.That(entMan.HasComponent<WGMegaphoneSpeakerComponent>(user), Is.False);

            Assert.That(hands.TryPickupAnyHand(user, megaphone), Is.True);
            chat.TrySendInGameICMessage(user, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(comp.NextUse, Is.GreaterThan(TimeSpan.Zero));

            // The voice is distorted for the line, including one a radio voices a tick later.
            var voice = new SpeechVoiceModifyEvent(new SpeechVoice());
            entMan.EventBus.RaiseLocalEvent(user, ref voice);
            Assert.That(voice.Megaphone, Is.EqualTo(1));
        });

        // The marker expires on its own.
        await server.WaitRunTicks(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGMegaphoneSpeakerComponent>(user), Is.False);

            // Recharging: the next message is plain.
            entMan.EventBus.RaiseEvent(EventSource.Local, new TransformSpeechEvent(user, "hello"));
            Assert.That(entMan.HasComponent<WGMegaphoneSpeakerComponent>(user), Is.False);

            // Recharged and emagged: the overloaded style applies.
            comp.NextUse = TimeSpan.Zero;
            var emagCard = entMan.SpawnEntity("Emag", map.GridCoords);
            Assert.That(emag.TryEmagEffect(emagCard, user, megaphone), Is.True);
            Assert.That(comp.Emagged, Is.True);
            entMan.EventBus.RaiseEvent(EventSource.Local, new TransformSpeechEvent(user, "hello"));
            Assert.That(entMan.GetComponent<WGMegaphoneSpeakerComponent>(user).Verb.Id, Is.EqualTo("WGMegaphoneEmagged"));

            var voice = new SpeechVoiceModifyEvent(new SpeechVoice());
            entMan.EventBus.RaiseLocalEvent(user, ref voice);
            Assert.That(voice.Megaphone, Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RadioUsesMegaphoneSpeechStyle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var hands = entities.System<SharedHandsSystem>();
        var chat = entities.System<ChatSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnEntity("MobHuman", map.GridCoords);
            var receiver = entities.SpawnEntity(null, map.GridCoords);
            entities.EnsureComponent<IntrinsicRadioTransmitterComponent>(user);
            entities.EnsureComponent<TelecomExemptComponent>(user);
            entities.EnsureComponent<ActiveRadioComponent>(receiver).Channels.Add("Common");
            var probe = entities.AddComponent<WGMegaphoneRadioProbeComponent>(receiver);
            var megaphone = entities.SpawnEntity("WGMegaphone", map.GridCoords);
            var comp = entities.GetComponent<WGMegaphoneComponent>(megaphone);

            chat.TrySendInGameICMessage(user, ";plain", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(probe.Deliveries, Is.EqualTo(1));
            var plain = probe.Text;
            Assert.That(plain, Does.Not.Contain("size=16]"));

            Assert.That(hands.TryPickupAnyHand(user, megaphone), Is.True);
            chat.TrySendInGameICMessage(user, ";amplified", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(probe.Deliveries, Is.EqualTo(2));
            Assert.That(probe.Text, Does.Contain("size=16]").And.Contain("[bold]Amplified"));
            Assert.That(probe.Obfuscated, Does.Contain("size=16]").And.Contain("[bold]"));

            chat.TrySendInGameICMessage(user, ";recharging", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(probe.Deliveries, Is.EqualTo(3));
            Assert.That(probe.Text, Does.Not.Contain("size=16]"));

            comp.NextUse = TimeSpan.Zero;
            comp.Emagged = true;
            chat.TrySendInGameICMessage(user, ";overloaded", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(probe.Deliveries, Is.EqualTo(4));
            Assert.That(probe.Text, Does.Contain("size=24]").And.Contain("[bold]Overloaded"));
            Assert.That(probe.Obfuscated, Does.Contain("size=24]").And.Contain("[bold]"));
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>Records radio messages for the megaphone formatting test.</summary>
[RegisterComponent]
public sealed partial class WGMegaphoneRadioProbeComponent : Component
{
    public int Deliveries;
    public string Text = string.Empty;
    public string Obfuscated = string.Empty;
}

/// <summary>Captures radio deliveries without changing the radio filters.</summary>
public sealed class WGMegaphoneRadioProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMegaphoneRadioProbeComponent, RadioReceiveEvent>(OnReceive);
    }

    private void OnReceive(Entity<WGMegaphoneRadioProbeComponent> ent, ref RadioReceiveEvent args)
    {
        ent.Comp.Deliveries++;
        ent.Comp.Text = args.OriginalChatMsg.WrappedMessage;
        ent.Comp.Obfuscated = args.LanguageObfuscatedChatMsg.WrappedMessage;
    }
}
