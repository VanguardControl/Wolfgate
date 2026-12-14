using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.ChatFade;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Tests._WG.Options;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.ChatTextSize;
using Content.Shared._WG.Shortband;
using Content.Shared.Chat;
using Content.Shared.Radio.Components;
using Content.Shared.Shuttles.Components;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Shortband;

/// <summary>Checks signal origins on delivered shortband messages.</summary>
[TestFixture]
public sealed class WGShortbandTest
{
    [Test]
    public async Task OriginIsCapturedForBothLanguagesOnlyOnShortband()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();

        await server.WaitAssertion(() =>
        {
            var probe = server.System<WGShortbandProbeSystem>();
            var radio = server.System<RadioSystem>();
            var metadata = server.System<MetaDataSystem>();
            var sender = entities.SpawnEntity("MobHuman", map.GridCoords);
            var receiver = entities.SpawnEntity(null, map.GridCoords);
            entities.EnsureComponent<TelecomExemptComponent>(sender);
            var active = entities.EnsureComponent<ActiveRadioComponent>(receiver);
            active.Channels.Add("Traffic");
            active.Channels.Add("Common");
            entities.EnsureComponent<WGShortbandProbeComponent>(receiver);

            const string originalName = "Ship [ALPHA] \"Signal\"";
            metadata.SetEntityName(map.Grid.Owner, originalName);
            probe.Heard.Clear();
            radio.SendRadioMessage(sender, "Testing shortband", "Traffic", sender);
            Assert.That(probe.Heard, Has.Count.EqualTo(1));
            var (understood, obfuscated) = probe.Heard[0];
            var expected = WGShortbandOrigin.Link(originalName);
            Assert.That(understood, Does.Contain($"\\[Shortband\\] {expected}"));
            Assert.That(obfuscated, Does.Contain($"\\[Shortband\\] {expected}"));
            Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(understood));
            Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(obfuscated));

            metadata.SetEntityName(map.Grid.Owner, "Renamed");
            Assert.That(understood, Does.Contain(expected), "Earlier messages retain their original location.");

            var shuttles = server.System<ShuttleSystem>();
            foreach (var flag in new[] { IFFFlags.HideLabel, IFFFlags.Hide, IFFFlags.HideLabelAlways })
            {
                shuttles.AddIFFFlag(map.Grid.Owner, flag);
                probe.Heard.Clear();
                radio.SendRadioMessage(sender, "Testing hidden shortband", "Traffic", sender);
                Assert.That(probe.Heard, Has.Count.EqualTo(1));
                var hiddenVariants = new[] { probe.Heard[0].Understood, probe.Heard[0].Obfuscated };
                foreach (var variant in hiddenVariants)
                {
                    Assert.That(variant, Does.Contain($"\\[Shortband\\] {WGShortbandOrigin.Link(null)}"));
                    Assert.That(variant, Does.Not.Contain(WGShortbandOrigin.Link("Renamed")));
                    Assert.That(variant, Does.Not.Contain("Renamed"));
                }

                shuttles.RemoveIFFFlag(map.Grid.Owner, flag);
                Assert.That(hiddenVariants[0], Does.Contain(WGShortbandOrigin.Link(null)),
                    "Re-enabling IFF does not reveal the origin of an earlier transmission.");
            }

            probe.Heard.Clear();
            radio.SendRadioMessage(sender, "Testing visible shortband", "Traffic", sender);
            Assert.That(probe.Heard, Has.Count.EqualTo(1));
            Assert.That(probe.Heard[0].Understood, Does.Contain(WGShortbandOrigin.Link("Renamed")));
            Assert.That(understood, Does.Contain(expected), "IFF changes do not rewrite earlier messages.");

            probe.Heard.Clear();
            radio.SendRadioMessage(sender, "Testing common", "Common", sender);
            Assert.That(probe.Heard, Has.Count.EqualTo(1));
            Assert.That(probe.Heard[0].Understood, Does.Not.Contain(WGShortbandOrigin.Tag));

            var spaceSender = entities.SpawnEntity("MobHuman", new MapCoordinates(new Vector2(100, 100), map.MapId));
            entities.EnsureComponent<TelecomExemptComponent>(spaceSender);
            probe.Heard.Clear();
            radio.SendRadioMessage(spaceSender, "Testing space", "Traffic", spaceSender);
            Assert.That(probe.Heard, Has.Count.EqualTo(1));
            Assert.That(probe.Heard[0].Understood, Does.Contain($"\\[Shortband\\] {WGShortbandOrigin.Link(null)}"));
            Assert.That(probe.Heard[0].Obfuscated, Does.Contain($"\\[Shortband\\] {WGShortbandOrigin.Link(null)}"));

            entities.DeleteEntity(sender);
            entities.DeleteEntity(receiver);
            entities.DeleteEntity(spaceSender);
            probe.Heard.Clear();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void LinkPayloadRoundTripsAndRejectsMalformedValues()
    {
        var link = FormattedMessage.FromMarkupOrThrow(WGShortbandOrigin.Link("Ship [ALPHA] \"Signal\""));
        Assert.That(link.Nodes[0].Value.TryGetString(out var payload), Is.True);
        Assert.That(WGShortbandOrigin.TryRead(payload, out var origin), Is.True);
        Assert.That(origin, Is.EqualTo("Ship [ALPHA] \"Signal\""));
        Assert.That(WGShortbandOrigin.TryRead("-", out origin), Is.True);
        Assert.That(origin, Is.Null);
        Assert.That(WGShortbandOrigin.TryRead("invalid!", out _), Is.False);
    }

    [Test]
    public async Task TooltipAndSettingRefreshExistingChat()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client;
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var cfg = client.ResolveDependency<IConfigurationManager>();
            var tags = client.ResolveDependency<MarkupTagManager>();
            var chat = ui.GetUIController<ChatUIController>();
            var previous = cfg.GetCVar(WGShortbandCVars.ShowOrigin);
            var previousSize = cfg.GetCVar(ChatTextSizeCVars.Size);
            ChatBox? box = null;
            ChatMessage? message = null;
            try
            {
                Assert.That(WGShortbandCVars.ShowOrigin.DefaultValue, Is.False);
                cfg.SetCVar(WGShortbandCVars.ShowOrigin, false);
                Assert.That(tags.TryGetMarkupTagHandler(WGShortbandOrigin.Tag, null, out var handler), Is.True);
                var unknownNode = FormattedMessage.FromMarkupOrThrow(WGShortbandOrigin.Link(null)).Nodes[0];
                Assert.That(handler!.TryCreateControl(unknownNode, out var unknown), Is.True);
                Assert.That(((Label) unknown!).ToolTip, Is.EqualTo("Origin: Unknown"));
                unknown.Dispose();

                box = new ChatBox { SetSize = new Vector2(400, 300) };
                ui.WindowRoot.AddChild(box);
                message = new ChatMessage(ChatChannel.Radio, "hello",
                    $"\\[Shortband\\] {WGShortbandOrigin.Link("The Far Horizon")} Ada says, \"hello\"",
                    NetEntity.Invalid, null);
                chat.ProcessChatMessage(message, false);
                var log = box.FindControl<OutputPanel>("Contents");
                Label Origin() => log.Children.OfType<Label>().Single(label => label.ToolTip == "Origin: The Far Horizon");
                Assert.That(Origin().Text, Is.EqualTo("[?]"));

                OptionsTabTestHelper.AssertCheckBoxesApply<WGChatTab>(cfg,
                    ("ShowShortbandOriginCheckBox", WGShortbandCVars.ShowOrigin));
                Assert.That(Origin().Text, Is.EqualTo("[?]"), "Restoring the setting refreshes the existing line.");
                cfg.SetCVar(WGShortbandCVars.ShowOrigin, true);
                Assert.That(Origin().Text, Is.EqualTo("[The Far Horizon]"));
                Assert.That(Origin().ToolTip, Is.EqualTo("Origin: The Far Horizon"));

                var updateSize = typeof(ChatBox).GetMethod("WgUpdateTextSize", BindingFlags.Instance | BindingFlags.NonPublic)!;
                cfg.SetCVar(WGShortbandCVars.ShowOrigin, false);
                var existing = Origin();
                foreach (var size in new[] { 16, 24 })
                {
                    cfg.SetCVar(ChatTextSizeCVars.Size, size);
                    updateSize.Invoke(box, null);
                    log.ForceRunStyleUpdate();
                    Assert.That(Origin(), Is.SameAs(existing));
                    Assert.That(log.TryGetStyleProperty<Font>("font", out var chatFont), Is.True);
                    Assert.That(Origin().TryGetStyleProperty<Font>(Label.StylePropertyFont, out var originFont), Is.True);
                    Assert.That(originFont, Is.SameAs(chatFont));
                }

                cfg.SetCVar(WGShortbandCVars.ShowOrigin, true);
                log.ForceRunStyleUpdate();
                Assert.That(log.TryGetStyleProperty<Font>("font", out var inlineChatFont), Is.True);
                Assert.That(Origin().TryGetStyleProperty<Font>(Label.StylePropertyFont, out var inlineFont), Is.True);
                Assert.That(inlineFont, Is.SameAs(inlineChatFont));
                cfg.SetCVar(ChatTextSizeCVars.Size, 0);
                updateSize.Invoke(box, null);
                log.ForceRunStyleUpdate();
                if (Origin().TryGetStyleProperty<Font>(Label.StylePropertyFont, out var defaultFont))
                    Assert.That(defaultFont, Is.Not.SameAs(inlineFont));

                var original = log.GetMessage(^1);
                log.SetMessage(^1, WGChatFade.Scale(original, 0.25f), tagsAllowed: null);
                var faded = Origin();
                Assert.That(faded.Modulate.A, Is.EqualTo(0.25f).Within(0.001f));
                var normalColor = faded.FontColorOverride;
                typeof(Control).GetMethod("MouseEntered", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(faded, null);
                Assert.That(faded.FontColorOverride, Is.Not.EqualTo(normalColor));
                Assert.That(faded.Modulate.A, Is.EqualTo(0.25f).Within(0.001f));
                typeof(Control).GetMethod("MouseExited", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(faded, null);
                Assert.That(faded.FontColorOverride, Is.EqualTo(normalColor));
                Assert.That(faded.Modulate.A, Is.EqualTo(0.25f).Within(0.001f));

                log.SetMessage(^1, WGChatFade.Scale(log.GetMessage(^1), 0.6f), tagsAllowed: null);
                Assert.That(Origin().Modulate.A, Is.EqualTo(0.6f).Within(0.001f));
                log.SetMessage(^1, WGChatFade.Scale(log.GetMessage(^1), 1f), tagsAllowed: null);
                Assert.That(Origin().Modulate.A, Is.EqualTo(1f));
            }
            finally
            {
                box?.Dispose();
                if (message != null)
                    chat.History.RemoveAll(entry => ReferenceEquals(entry.Msg, message));
                cfg.SetCVar(WGShortbandCVars.ShowOrigin, previous);
                cfg.SetCVar(ChatTextSizeCVars.Size, previousSize);
            }
        });
        await pair.CleanReturnAsync();
    }
}

/// <summary>Marks a test receiver whose radio messages are recorded.</summary>
[RegisterComponent]
public sealed partial class WGShortbandProbeComponent : Component;

/// <summary>Records both language variants delivered to test receivers.</summary>
public sealed class WGShortbandProbeSystem : EntitySystem
{
    public readonly List<(string Understood, string Obfuscated)> Heard = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShortbandProbeComponent, RadioReceiveEvent>(OnReceive);
    }

    private void OnReceive(Entity<WGShortbandProbeComponent> ent, ref RadioReceiveEvent args)
    {
        Heard.Add((args.OriginalChatMsg.WrappedMessage, args.LanguageObfuscatedChatMsg.WrappedMessage));
    }
}
