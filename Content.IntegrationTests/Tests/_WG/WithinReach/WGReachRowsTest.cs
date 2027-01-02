#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.WithinReach;
using Content.Client._WG.WithinReach.UI;
using Content.Shared._WG.WithinReach;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.WithinReach;

/// <summary>The rows and the places on the screen of the Within Reach window, which need no game.</summary>
[TestFixture]
[TestOf(typeof(WGReachRows))]
public sealed class WGReachRowsTest
{
    private static WGReachThing Thing(int id, string name, WGItemKinds kinds = WGItemKinds.Other, ulong looks = 0)
    {
        return new WGReachThing(new EntityUid(id))
        {
            Place = WGReachPlaceId.Floor,
            Key = new WGReachKey(name, name, looks),
            Kinds = kinds,
        };
    }

    private static void Update(WGReachRows rows, List<WGReachThing> things, bool hold = false, WGItemKinds kind = WGItemKinds.None,
        string search = "")
    {
        rows.Update(things, WGReachPlaceId.Everything, kind, search, hold);
    }

    /// <summary>Things that are the same share a row, and a half-used one gets its own. Kinds come in their order.</summary>
    [Test]
    public void OnlyTheSameShareARow()
    {
        var things = new List<WGReachThing>
        {
            Thing(1, "wrapper", WGItemKinds.Trash),
            Thing(2, "medkit", WGItemKinds.Medical, looks: 1),
            Thing(3, "wrench", WGItemKinds.Tools),
            Thing(4, "medkit", WGItemKinds.Medical, looks: 2),
            Thing(5, "medkit", WGItemKinds.Medical, looks: 1),
        };
        var rows = new WGReachRows();
        Update(rows, things);
        Assert.Multiple(() =>
        {
            Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "medkit", "medkit", "wrench", "wrapper" }));
            Assert.That(rows.Rows.Select(row => row.Items.Count), Is.EqualTo(new[] { 2, 1, 1, 1 }));
            Assert.That(rows.Count, Is.EqualTo(5));
        });

        Update(rows, things, kind: WGItemKinds.Medical);
        Assert.That(rows.Count, Is.EqualTo(3));
        Update(rows, things, search: "WR");
        Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "wrench", "wrapper" }));
    }

    /// <summary>A row takes the kinds its things have by now, and its place by them.</summary>
    [Test]
    public void RowsFollowTheirKinds()
    {
        var wrench = Thing(1, "wrench");
        var things = new List<WGReachThing> { wrench, Thing(2, "bread", WGItemKinds.Food) };
        var rows = new WGReachRows();
        Update(rows, things);
        Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "bread", "wrench" }));

        wrench.Kinds = WGItemKinds.Tools;
        Update(rows, things);
        Assert.Multiple(() =>
        {
            Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "wrench", "bread" }), "The row kept its old place.");
            Assert.That(rows.Rows[0].Kinds, Is.EqualTo(WGItemKinds.Tools), "The row kept its old kind.");
        });
    }

    /// <summary>What is in the player's own bag isn't part of everything that can be taken.</summary>
    [Test]
    public void OwnBagIsAPlaceOfItsOwn()
    {
        var bag = new WGReachPlaceId(WGReachPlaceKind.Bag, new EntityUid(9));
        var stowed = Thing(1, "wrench");
        stowed.Place = bag;
        Assert.Multiple(() =>
        {
            Assert.That(WGReachRows.Fits(stowed, WGReachPlaceId.Everything, WGItemKinds.None, ""), Is.False);
            Assert.That(WGReachRows.Fits(stowed, bag, WGItemKinds.None, ""), Is.True);
        });
    }

    /// <summary>While held, no row moves: an empty one stays, a new one goes to the end. Let go, they close up.</summary>
    [Test]
    public void RowsHoldStill()
    {
        var things = new List<WGReachThing> { Thing(1, "a"), Thing(2, "b"), Thing(3, "d") };
        var rows = new WGReachRows();
        Update(rows, things);

        things.RemoveAt(1);
        things.Add(Thing(4, "c"));
        Update(rows, things, hold: true);
        Assert.Multiple(() =>
        {
            Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "a", "b", "d", "c" }));
            Assert.That(rows.Rows[1].Gone);
            Assert.That(rows.Rows[1].Shown, Is.EqualTo(new EntityUid(2)));
            Assert.That(rows.Count, Is.EqualTo(3));
        });

        Update(rows, things);
        Assert.That(rows.Rows.Select(row => row.Key.Name), Is.EqualTo(new[] { "a", "c", "d" }));
    }

    /// <summary>A name that doesn't fit is cut at its end, with an ellipsis.</summary>
    [Test]
    public void NamesStartAtTheirFirstLetter()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGReachCaption.OneLine("Everything", 10, text => text.Length), Is.EqualTo("Everything"));
            Assert.That(WGReachCaption.OneLine("Everything", 6, text => text.Length), Is.EqualTo("Every\u2026"));
            Assert.That(WGReachCaption.OneLine("bruise pack (15)", 8, text => text.Length), Is.EqualTo("bruise\u2026"));
        });
    }

    /// <summary>The window above the hands and the drawer stay clear of the rest of the HUD.</summary>
    [Test]
    [TestCase(1280, 720)]
    [TestCase(1920, 1080)]
    public void PlacesStayClearOfTheHud(int width, int height)
    {
        var area = new UIBox2(0, 0, width, height);
        var hands = UIBox2.FromDimensions(new Vector2(width / 2f - 200, height - 75), new Vector2(400, 70));
        var hud = new List<UIBox2>
        {
            // Actions, inventory, targeting doll and chat.
            UIBox2.FromDimensions(new Vector2(10, 40), new Vector2(70, height / 2f)),
            UIBox2.FromDimensions(new Vector2(5, height - 210), new Vector2(210, 205)),
            UIBox2.FromDimensions(new Vector2(width - 105, height - 165), new Vector2(100, 160)),
            UIBox2.FromDimensions(new Vector2(width - 400, 10), new Vector2(390, 250)),
        };

        var none = new List<UIBox2>();
        var bag = UIBox2.FromDimensions(new Vector2(width / 2f - 115, hands.Top - 130), new Vector2(230, 120));
        var bags = new List<UIBox2>
        {
            UIBox2.FromDimensions(new Vector2(width / 2f - 300, hands.Top - 130), new Vector2(230, 120)),
            UIBox2.FromDimensions(new Vector2(width / 2f + 70, hands.Top - 100), new Vector2(230, 90)),
        };

        // Higher than there is room over it.
        var tall = UIBox2.FromDimensions(new Vector2(width / 2f - 60, hands.Top - height + 200), new Vector2(120, height - 210));
        foreach (var storages in new[] { none, new List<UIBox2> { bag }, bags, new List<UIBox2> { tall } })
        {
            var tray = WGReachLayout.Tray(area, hands.Top, storages, hud);
            Assert.Multiple(() =>
            {
                Assert.That(tray.Height, Is.GreaterThanOrEqualTo(WGReachLayout.MinHeight));
                Assert.That(tray.Width, Is.GreaterThanOrEqualTo(WGReachLayout.MinWidth));
                Assert.That(Overlap(tray, hands), Is.False, "The tray covers the hands.");
                foreach (var part in storages)
                {
                    Assert.That(Overlap(tray, part), Is.False, $"The tray {tray} covers the bag {part}.");
                }

                // Beside a bag this tall there is only as much width as the screen has.
                if (storages.Contains(tall) && width < 1900)
                    return;

                foreach (var part in hud)
                {
                    Assert.That(Overlap(tray, part), Is.False, $"The tray {tray} covers {part}.");
                }
            });
        }

        // Windows of bags that the player put somewhere: on the left, in the middle, and one that leaves no place.
        var left = UIBox2.FromDimensions(new Vector2(width * 0.25f - 115, height / 2f - 60), new Vector2(230, 120));
        var middle = UIBox2.FromDimensions(new Vector2(width / 2f - 115, hands.Top - 200), new Vector2(230, 120));
        foreach (var floating in new[] { new List<UIBox2> { left }, new List<UIBox2> { middle } })
        {
            var tray = WGReachLayout.Tray(area, hands.Top, none, floating, hud);
            Assert.That(floating.Any(window => Overlap(tray, window)), Is.False, $"The tray {tray} covers {floating[0]}.");
            Assert.That(Overlap(tray, hands), Is.False);
        }

        var all = new List<UIBox2> { area };
        Assert.That(WGReachLayout.Tray(area, hands.Top, none, all, hud), Is.EqualTo(WGReachLayout.Tray(area, hands.Top, none, hud)));

        hud.Add(hands);
        var drawer = WGReachLayout.Drawer(area, hud);
        Assert.Multiple(() =>
        {
            Assert.That(drawer.Height, Is.GreaterThanOrEqualTo(WGReachLayout.MinHeight));
            foreach (var part in hud)
            {
                Assert.That(Overlap(drawer, part), Is.False, $"The drawer {drawer} covers {part}.");
            }
        });
        foreach (var corner in new[] { Vector2.Zero, new Vector2(width, height), new Vector2(width, 0) })
        {
            var box = WGReachLayout.Pointer(corner, area.Size);
            Assert.That(box.Left >= 0 && box.Top >= 0 && box.Right <= width && box.Bottom <= height, $"{box} at {corner}");
        }
    }

    private static bool Overlap(UIBox2 a, UIBox2 b)
    {
        return a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
    }
}
