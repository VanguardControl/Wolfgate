#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatInput;

/// <summary>Messages sent from the composer can be put back in it.</summary>
[TestFixture]
[TestOf(typeof(WGChatComposeWindow))]
public sealed class WGComposerSentTest
{
    [Test]
    public async Task SentMessagesComeBackToTheEditor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var chat = ui.GetUIController<ChatUIController>();
            var box = new ChatInputBox();
            ui.StateRoot.AddChild(box);
            box.ChannelSelector.Select(ChatSelectChannel.OOC);
            chat.WgComposerDraft = null;
            var before = chat.WgComposerSent.Count;

            const string post = "first line\nsecond line";
            var composer = Open(box);
            Assert.That(composer.SentButton.Disabled, Is.EqualTo(before == 0), "With nothing sent the list has nothing to show.");

            // One that doesn't go out isn't kept.
            composer.Send();
            Assert.That(composer.IsOpen, Is.True);
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(before));

            composer.Editor.TextRope = new Rope.Leaf(post);
            composer.Send();
            Assert.That(composer.IsOpen, Is.False, "The message wasn't sent.");
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(before + 1), "The sent message wasn't kept.");
            var ooc = ChannelSelectorButton.ChannelSelectorName(ChatSelectChannel.OOC);
            Assert.That(WGChatComposeWindow.SentLabel(chat.WgComposerSent[0]), Is.EqualTo($"{ooc}: first line"));

            // It comes back whole, under what is typed, and the picked channel stays.
            composer = Open(box);
            Assert.That(composer.SentButton.Disabled, Is.False);
            composer.PickChannel(ChatSelectChannel.LOOC);
            composer.PickSent(0);
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo(post));
            Assert.That(composer.PickedChannel, Is.EqualTo(ChatSelectChannel.LOOC), "Picking a message changed the channel.");
            composer.Editor.TextRope = new Rope.Leaf("typed");
            composer.PickSent(0);
            Assert.That(Rope.Collapse(composer.Editor.TextRope), Is.EqualTo($"typed\n{post}"), "Picking a message lost what was typed.");
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            // Newest first, one sent again only once, and no more than the limit.
            for (var i = 0; i < ChatUIController.WgComposerSentMax + 5; i++)
            {
                chat.WgRememberComposed(new WGComposerSent($"message {i}", ooc));
            }

            chat.WgRememberComposed(new WGComposerSent("message 10", ooc));
            Assert.That(chat.WgComposerSent, Has.Count.EqualTo(ChatUIController.WgComposerSentMax));
            Assert.That(chat.WgComposerSent[0].Text, Is.EqualTo("message 10"));
            Assert.That(chat.WgComposerSent.Count(sent => sent.Text == "message 10"), Is.EqualTo(1));

            // The list's button leaves room for a subtle emote's target list and Refresh, even in the smallest window.
            composer = new WGChatComposeWindow(box, subtle: true);
            composer.SetSize = composer.MinSize;
            composer.OpenCentered();
            composer.Measure(composer.MinSize);
            composer.Arrange(UIBox2.FromDimensions(Vector2.Zero, composer.MinSize));
            var toolbar = composer.SentButton.Parent!;
            var refresh = toolbar.Children.Last();
            var shown = refresh.DesiredSize.X;
            refresh.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
            Assert.That(shown, Is.EqualTo(refresh.DesiredSize.X), "The toolbar has no room for its last button.");
            Assert.That(composer.ReachPicker.Width, Is.GreaterThanOrEqualTo(composer.ReachPicker.MinWidth), "The target list is squeezed.");
            composer.Editor.TextRope = Rope.Leaf.Empty;
            composer.Close();

            box.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    private static WGChatComposeWindow Open(ChatInputBox box)
    {
        var composer = new WGChatComposeWindow(box);
        composer.OpenCentered();
        return composer;
    }
}
