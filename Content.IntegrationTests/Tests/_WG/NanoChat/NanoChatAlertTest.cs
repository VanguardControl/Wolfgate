#nullable enable
using Content.Client._WG.NanoChat;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client.Options.UI;
using Content.Server._WG.NanoChat;
using Content.Server.CartridgeLoader;
using Content.Shared._WG.NanoChat;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.PDA;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using ServerNanoChat = Content.Server._WG.NanoChat.NanoChatSystem;

namespace Content.IntegrationTests.Tests._WG.NanoChat;

/// <summary>A ColoTalk message sounds an alert to whoever carries the PDA, as loud as they set it, unless it is muted.</summary>
[TestFixture]
[TestOf(typeof(NanoChatAlertSystem))]
public sealed class NanoChatAlertTest
{
    [Test]
    public async Task MessageAlertsWhoCarriesThePda()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alerts = client.System<NanoChatAlertSystem>();

        EntityUid sender = default;
        EntityUid receiver = default;
        await server.WaitAssertion(() =>
        {
            var telecom = entMan.SpawnAttachedTo("TelecomServerFilledCommon", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(telecom, false);
            sender = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            receiver = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, receiver), Is.True);
        });
        await SetVolume(1f);

        // The power net updates twice a second.
        await pair.RunTicksSync(90);
        Assert.That(alerts.LastVolume, Is.Null);

        await SendMessage("loud");
        var full = alerts.LastVolume;
        Assert.That(full, Is.Not.Null, "The message sounded no alert.");

        await SetVolume(0.25f);
        await SendMessage("quiet");
        var quiet = alerts.LastVolume;
        Assert.That(quiet, Is.LessThan(full), "The alert ignores its volume setting.");

        // Neither of these may play one, so the last volume stays the quiet one's.
        await SetVolume(0f);
        await SendMessage("silent");
        await SetVolume(1f);
        await server.WaitPost(() => entMan.System<ServerNanoChat>().SetNotificationsMuted(Card(receiver), true));
        await SendMessage("muted");
        await server.WaitPost(() =>
        {
            entMan.System<ServerNanoChat>().SetNotificationsMuted(Card(receiver), false);
            entMan.GetComponent<CartridgeLoaderComponent>(receiver).NotificationsEnabled = false;
        });
        await SendMessage("notifications off");
        Assert.That(alerts.LastVolume, Is.EqualTo(quiet), "An alert played at volume 0 or while muted.");

        await client.WaitAssertion(() =>
        {
            client.CfgMan.SetCVar(NanoChatCVars.AlertVolume, 0.25f);
            var tab = new WGAudioTab();
            Assert.That(tab.FindControl<OptionSlider>("ColoTalkAlertVolumeSlider").Slider.Value, Is.EqualTo(0.25f).Within(0.01f));
        });

        await SetVolume(NanoChatCVars.AlertVolume.DefaultValue);
        await pair.CleanReturnAsync();
        return;

        Entity<NanoChatCardComponent> Card(EntityUid pda)
        {
            var id = entMan.GetComponent<PdaComponent>(pda).ContainedId!.Value;
            return (id, entMan.GetComponent<NanoChatCardComponent>(id));
        }

        async Task SetVolume(float volume)
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(NanoChatCVars.AlertVolume, volume));
        }

        async Task SendMessage(string text)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.System<CartridgeLoaderSystem>().TryGetProgram<NanoChatCartridgeComponent>(sender, out var program, out _), Is.True);
                var msg = new NanoChatUiMessageEvent(NanoChatUiMessageType.SendMessage, Card(receiver).Comp.Number!.Value, text)
                {
                    LoaderUid = entMan.GetNetEntity(sender),
                    Actor = sender,
                    User = sender,
                };
                entMan.EventBus.RaiseLocalEvent<CartridgeMessageEvent>(program!.Value, msg);
                Assert.That(Card(receiver).Comp.Messages[Card(sender).Comp.Number!.Value][^1].Content, Is.EqualTo(text), "The message didn't arrive.");
            });

            // Past the gap one sender has to leave between two messages.
            await pair.RunTicksSync(90);
        }
    }
}
