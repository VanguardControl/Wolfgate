using System.Collections.Generic;
using System.Numerics;
using Content.Client._WG.Cathedral.Laws;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>Where words from past the edge of the screen are written when the menu, the chat or other words are there already.</summary>
[TestFixture]
[TestOf(typeof(WGPastTheEdgeOverlay))]
public sealed class WGPastTheEdgeTest
{
    private static readonly UIBox2 View = new(6f, 6f, 1274f, 954f);
    private static readonly Vector2 Size = new(100f, 14f);

    /// <summary>The menu along the top, the chat beside it, the actions down the left.</summary>
    private static List<UIBox2> Hud() => new() { new UIBox2(4f, 4f, 791f, 85f), new UIBox2(799f, 4f, 1276f, 241f), new UIBox2(4f, 93f, 148f, 849f) };

    // In the open.
    [TestCase(600f, 940f, 600f, 940f)]
    // From above, behind the menu: below it.
    [TestCase(550f, 6f, 550f, 85f)]
    // From above, where the menu and the chat meet: below the menu, and left of the chat.
    [TestCase(745f, 6f, 699f, 85f)]
    // From above, behind the chat, near its lower end: below it.
    [TestCase(1000f, 200f, 1000f, 241f)]
    // From the left, behind the actions: beside them.
    [TestCase(6f, 500f, 148f, 500f)]
    // In the corner above them.
    [TestCase(6f, 6f, 148f, 85f)]
    public void ClearOfTheHud(float x, float y, float left, float top)
    {
        Assert.That(WGPastTheEdgeOverlay.Free(new Vector2(x, y), Size, View, Hud()), Is.EqualTo(new Vector2(left, top)));
    }

    /// <summary>Two who speak in the same place are both read, and what there is no room for stays where it would have been.</summary>
    [Test]
    public void ClearOfEachOther()
    {
        var covers = Hud();
        var wanted = new Vector2(550f, 6f);
        for (var line = 0; line < 3; line++)
        {
            var spot = WGPastTheEdgeOverlay.Free(wanted, Size, View, covers);
            Assert.That(spot, Is.EqualTo(new Vector2(550f, 85f + line * Size.Y)));
            covers.Add(UIBox2.FromDimensions(spot, Size));
        }

        covers.Add(new UIBox2(0f, 0f, 1280f, 960f));
        Assert.That(WGPastTheEdgeOverlay.Free(wanted, Size, View, covers), Is.EqualTo(wanted));
    }
}
