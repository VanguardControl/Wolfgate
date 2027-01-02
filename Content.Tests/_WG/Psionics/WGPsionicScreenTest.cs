using System.Numerics;
using Content.Client._WG.Psionics;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Psionics;

/// <summary>Edge effects stay on the edges of the window, and the Undercurrent's panel clear of the action buttons.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicScreen))]
public sealed class WGPsionicScreenTest
{
    private static readonly UIBox2 Area = new(0, 0, 1280, 800);
    private static readonly Vector2 Panel = new(200, 100);

    [Test]
    public void EdgesFollowTheWindowWhenTheViewIsLarger()
    {
        var window = new UIBox2i(0, 0, 1280, 800);
        Assert.That(WGPsionicScreen.Seen(new UIBox2i(-32, 40, 1312, 760), window), Is.EqualTo(new UIBox2i(0, 40, 1280, 760)));
    }

    [Test]
    public void EdgesFollowTheViewWhenItFits()
    {
        var view = new UIBox2i(100, 40, 1180, 760);
        Assert.That(WGPsionicScreen.Seen(view, new UIBox2i(0, 0, 1280, 800)), Is.EqualTo(view));
    }

    [Test]
    public void PanelStandsBesideTheActionButtons()
    {
        var one = new UIBox2(0, 340, 64, 404);
        var two = new UIBox2(68, 340, 132, 404);
        Assert.Multiple(() =>
        {
            Assert.That(WGPsionicScreen.LeftOf(Area, Panel, [one], 12f), Is.EqualTo(new Vector2(76, 350)));
            Assert.That(WGPsionicScreen.LeftOf(Area, Panel, [one, two], 12f), Is.EqualTo(new Vector2(144, 350)));
        });
    }

    [Test]
    public void PanelKeepsToTheSideWithoutButtonsThere()
    {
        var above = new UIBox2(0, 0, 600, 64);
        Assert.Multiple(() =>
        {
            Assert.That(WGPsionicScreen.LeftOf(Area, Panel, [], 12f), Is.EqualTo(new Vector2(12, 350)));
            Assert.That(WGPsionicScreen.LeftOf(Area, Panel, [above], 12f), Is.EqualTo(new Vector2(12, 350)));
        });
    }

    [Test]
    public void PanelNeverLeavesTheView()
    {
        var wide = new UIBox2(0, 0, 1200, 800);
        Assert.That(WGPsionicScreen.LeftOf(Area, Panel, [wide], 12f).X, Is.EqualTo(1080));
    }
}
