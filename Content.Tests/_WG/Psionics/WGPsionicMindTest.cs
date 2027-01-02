using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Psionics;

/// <summary>Shutting and opening an Esper's eyes, and where the powers sit behind them.</summary>
[TestFixture]
[TestOf(typeof(WGMindState))]
[TestOf(typeof(WGMindLayout))]
public sealed class WGPsionicMindTest
{
    private const float Frame = 1f / 60f;
    private const string Hush = "Hush";
    private const string Stasis = "Stasis";

    private static readonly Vector2 Half = new(200f, 120f);

    private static void Run(WGMindState mind, float seconds, float crack = 0f)
    {
        for (var t = 0f; t < seconds; t += Frame)
        {
            mind.Step(Frame, crack);
        }
    }

    [Test]
    public void LidsMeetAndPartAgain()
    {
        var mind = new WGMindState();
        Assert.That(mind.Awake);
        Assert.That(mind.Hud, Is.EqualTo(1f));

        mind.Close(WGMindPlace.Self);
        Run(mind, WGMindState.CloseSeconds / 2f);
        Assert.That(mind.Shut, Is.False, "the mind shows only once the lids have met.");
        Assert.That(mind.Eyes, Is.InRange(0.01f, 0.99f));

        Run(mind, WGMindState.CloseSeconds);
        Assert.That(mind.Shut);
        Assert.That(mind.Hud, Is.Zero);
        Assert.That(mind.Place, Is.EqualTo(WGMindPlace.Self));
        Assert.That(mind.Level, Is.EqualTo(2f).Within(0.01f), "shutting them on oneself doesn't pass through the room.");

        mind.Open();
        Assert.That(mind.Shut, Is.False, "the room is back as soon as they start to open.");
        Run(mind, WGMindState.OpenSeconds + Frame);
        Assert.That(mind.Awake);
        Assert.That(mind.Eyes, Is.EqualTo(1f));
    }

    /// <summary>Pain flashes over the room they open on. Being picked up only opens them.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public void StartledTheyOpenMidway(bool pain)
    {
        var mind = new WGMindState();
        mind.Close(WGMindPlace.Room);
        Run(mind, WGMindState.CloseSeconds / 2f);
        mind.Open(startled: true, pain: pain);
        Assert.That(mind.Flash, Is.EqualTo(pain ? 1f : 0f));
        Run(mind, WGMindState.StartleSeconds + Frame);
        Assert.That(mind.Awake);
        Run(mind, 1f);
        Assert.That(mind.Shut, Is.False, "they stay open.");
        Assert.That(mind.Flash, Is.Zero);
    }

    [Test]
    public void ReducedMotionSkipsTheLids()
    {
        var mind = new WGMindState { Calm = true };
        mind.Close(WGMindPlace.Room);
        mind.Step(Frame, 0f);
        Assert.That(mind.Shut);
        Assert.That(mind.Dark, Is.Zero);
        mind.Go(WGMindPlace.Under);
        mind.Step(Frame, 0f);
        Assert.That(mind.Level, Is.EqualTo(3f));
    }

    [Test]
    public void ThePulseBelongsToTheRoom()
    {
        var mind = new WGMindState();
        mind.Close(WGMindPlace.Room);
        Run(mind, WGMindState.CloseSeconds + Frame);
        var beats = 0;
        for (var t = 0f; t < WGMindState.BeatSeconds * 2.5f; t += Frame)
        {
            if (mind.Step(Frame, 0f))
                beats++;
        }

        Assert.That(beats, Is.EqualTo(2));
        mind.Go(WGMindPlace.Self);
        for (var t = 0f; t < WGMindState.BeatSeconds * 2f; t += Frame)
        {
            Assert.That(mind.Step(Frame, 0f), Is.False);
        }
    }

    [Test]
    public void CracksGrowAndHeal()
    {
        var mind = new WGMindState();
        mind.Close(WGMindPlace.Self);
        Run(mind, 2f, crack: 1f);
        Assert.That(mind.Crack, Is.EqualTo(1f));
        Run(mind, 1f);
        Assert.That(mind.Crack, Is.Zero);
    }

    [Test]
    public void PowersKeepTheWheelsDirections()
    {
        var seats = Seats(2, 1);
        Assert.That(seats.Single(seat => seat.Id == WGPsionics.BeStill).Angle, Is.EqualTo(180f), "going still is straight below.");
        Assert.That(At(seats, "Hush1").X, Is.Positive, "the first discipline climbs the right.");
        Assert.That(At(seats, "Stasis1").X, Is.Negative);
        Assert.That(At(seats, "Hush2").Y, Is.LessThan(At(seats, "Hush1").Y), "deeper is higher.");
        Assert.That(seats.Single(seat => seat.Id == "Hush2").Shell, Is.EqualTo(2f));
        Assert.That(seats.Single(seat => seat.Id == "Storm").Shell, Is.EqualTo(WGMindLayout.Outermost));
        Assert.That(seats.Single(seat => seat.Id == "Whisper").Arch, "what is done in other minds is overhead.");
        Assert.That(seats.Single(seat => seat.Id == "Hush1b").Shell, Is.EqualTo(1.62f).Within(0.01f));
    }

    [Test]
    public void DepthsToComeAreEmptySeats()
    {
        var (_, second) = WGPsionicRanks.Depths(WGPsionicRanks.Max);
        Assert.That(Seats(4, 1).Count(seat => seat.Id == null), Is.EqualTo(second - 1), "only depths with no power yet are empty.");
    }

    [Test]
    public void NothingSitsOnAnythingElse()
    {
        var seats = Seats(2, 1);
        foreach (var half in new[] { Half, new Vector2(320f, 180f), new Vector2(180f, 140f) })
        {
            for (var i = 0; i < seats.Count; i++)
            {
                for (var j = i + 1; j < seats.Count; j++)
                {
                    if (seats[i].Arch != seats[j].Arch)
                        continue;
                    var gap = (WGMindLayout.Offset(seats[i], half) - WGMindLayout.Offset(seats[j], half)).Length();
                    Assert.That(gap, Is.GreaterThan(15f), $"{seats[i]} and {seats[j]} at {half}");
                }
            }
        }
    }

    [Test]
    public void NothingSitsUnderTheChat()
    {
        // The chat of a 1280 by 800 window at twice the size, from the middle of the picture.
        var half = new Vector2(320f, 200f);
        var chat = new UIBox2(82f, -195f, 315f, -82f);
        var wide = new UIBox2(chat.TopLeft - new Vector2(14f), chat.BottomRight + new Vector2(14f));
        var before = Seats(4, 1);
        var after = Seats(4, 1);
        Assert.That(before.Any(seat => chat.Contains(WGMindLayout.Offset(seat, half))));
        WGMindLayout.Clear(after, half, chat);
        for (var i = 0; i < after.Count; i++)
        {
            var at = WGMindLayout.Offset(after[i], half);
            Assert.That(chat.Contains(at), Is.False, $"{after[i]}");
            Assert.That(after[i].Shell, Is.EqualTo(before[i].Shell), "a power never leaves its shell.");
            if (!wide.Contains(WGMindLayout.Offset(before[i], half)))
                Assert.That(after[i], Is.EqualTo(before[i]), "one that was clear stays where it was.");
            for (var j = i + 1; j < after.Count; j++)
            {
                if (after[i].Arch == after[j].Arch)
                    Assert.That((WGMindLayout.Offset(after[j], half) - at).Length(), Is.GreaterThan(15f), $"{after[i]} and {after[j]}");
            }
        }
    }

    private static Vector2 At(List<WGMindSeat> seats, string id) => WGMindLayout.Offset(seats.Single(seat => seat.Id == id), Half);

    private static List<WGMindSeat> Seats(int primary, int secondary)
    {
        return WGMindLayout.Arrange(new WGPsionicWheelPower[]
        {
            new(WGPsionics.Overdraw, WGPsionicPage.Core, null, null, 1),
            new("WGPsionicSink", WGPsionicPage.Core, null, null, 1),
            new("WGPsionicLook", WGPsionicPage.Core, null, null, 1),
            new(WGPsionics.BeStill, WGPsionicPage.Core, null, null, 1),
            new("WGPsionicResonance", WGPsionicPage.Core, null, null, 1),
            new("WGPsionicExchange", WGPsionicPage.Core, null, null, 1),
            new("WGPsionicPair", WGPsionicPage.Core, null, null, 1),
            new("Hush1", WGPsionicPage.Power, Hush, null, 1),
            new("Hush1b", WGPsionicPage.Power, Hush, "Hush1", 1),
            new("Hush2", WGPsionicPage.Power, Hush, null, 2),
            new("Hush3", WGPsionicPage.Power, Hush, null, 3),
            new("Hush4", WGPsionicPage.Power, Hush, null, 4),
            new("Stasis1", WGPsionicPage.Power, Stasis, null, 1),
            new("Storm", WGPsionicPage.Keystone, null, null, 1),
            new("Tide", WGPsionicPage.Keystone, null, null, 1),
            new("Whisper", WGPsionicPage.Undercurrent, null, null, 1),
        }, Hush, Stasis, primary, secondary);
    }
}
