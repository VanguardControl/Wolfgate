using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>The clock of the nave: its strokes, whom those in the pews turn to and for how long, and which voices are led.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNave))]
public sealed class WGCathedralNaveTest
{
    private static readonly WGSongPart[] Parts = Enum.GetValues<WGSongPart>();

    private static IEnumerable<TimeSpan> Breath(double step = 0.25)
    {
        for (var at = 0.0; at < WGCathedralBreath.Length; at += step)
            yield return TimeSpan.FromSeconds(WGCathedralBreath.Length * 7 + at);
    }

    /// <summary>Three strokes to a breath of four seconds each, and the last is the world's.</summary>
    [Test]
    public void ThreeStrokes()
    {
        var held = Breath().Where(WGCathedralNave.Held).ToList();
        Assert.That(held, Has.Count.EqualTo(3 * 4 * 4));
        foreach (var now in Breath().Where(now => WGCathedralBreath.Held(WGCathedralBreath.At(now))))
        {
            Assert.That(held, Does.Contain(now), "The world holds its breath and the nave doesn't.");
        }
    }

    /// <summary>A bell and the lamps go by this: at each of its strokes the nave is where the world is at the world's.</summary>
    [Test]
    public void ItsStrokesAreLikeTheWorlds()
    {
        foreach (var now in Breath())
        {
            Assert.That(WGCathedralNave.Into(now), Is.InRange(0, WGCathedralBreath.Length));
            Assert.That(WGCathedralBreath.Held(WGCathedralNave.Into(now)), Is.EqualTo(WGCathedralNave.Held(now)), $"It is wrong about {now}.");
        }
    }

    /// <summary>It has the hand on your side for you, until that one is seen to.</summary>
    [TestCase(WGLook.Left, false, false, WGLook.Left)]
    [TestCase(WGLook.Right, false, false, WGLook.Right)]
    [TestCase(WGLook.Left, true, false, WGLook.Right)]
    [TestCase(WGLook.Right, true, false, WGLook.Right)]
    [TestCase(WGLook.Left, false, true, WGLook.Left)]
    [TestCase(WGLook.Right, false, true, WGLook.Left)]
    [TestCase(WGLook.Left, true, true, WGLook.Ahead)]
    [TestCase(WGLook.Right, true, true, WGLook.Ahead)]
    [TestCase(WGLook.Ahead, true, false, WGLook.Ahead)]
    public void ItOffersTheHandThatIsLeft(WGLook side, bool left, bool right, WGLook hand)
    {
        Assert.That(WGCathedralNave.Offers(side, left, right), Is.EqualTo(hand));
    }

    /// <summary>They turn to whoever has the part that comes now, for as long as it lasts, and to nobody else.</summary>
    [TestCase(-5f, WGLook.Left)]
    [TestCase(5f, WGLook.Right)]
    public void HeadsTurn(float x, WGLook way)
    {
        foreach (var part in Parts)
        {
            var visitors = new List<WGNaveVisitor> { new(new Vector2(x, -3f), part, false, -1) };
            var turned = 0;
            foreach (var now in Breath())
            {
                var look = WGCathedralNave.Look(new Vector2(0f, -10f), visitors, now, 0.5f);
                if (look == WGLook.Ahead)
                    continue;

                turned++;
                Assert.That(look, Is.EqualTo(way));
                // Each takes a moment to look away again.
                Assert.That(WGCathedralBreath.Turn(now - TimeSpan.FromSeconds(0.1)), Is.EqualTo(part), "They look at somebody whose turn it isn't.");
            }

            Assert.That(turned, Is.GreaterThan(4 * 10), $"They hardly look at the {part}.");
        }
    }

    /// <summary>Nobody is waited for who has come in this breath, or who hears the whole of it already.</summary>
    [Test]
    public void TheyStopWaiting()
    {
        var now = Breath().First(at => WGCathedralBreath.Turn(at) == Parts[1] && WGCathedralBreath.Turn(at - TimeSpan.FromSeconds(3)) == Parts[1]);
        var breath = WGCathedralBreath.Count(now);
        var at = new Vector2(-5f, -3f);
        WGLook Look(bool whole, long hummed) => WGCathedralNave.Look(new Vector2(0f, -10f), new[] { new WGNaveVisitor(at, Parts[1], whole, hummed) }, now, 0f);
        Assert.That(Look(false, breath - 1), Is.EqualTo(WGLook.Left));
        Assert.That(Look(false, breath), Is.EqualTo(WGLook.Ahead));
        Assert.That(Look(true, breath - 1), Is.EqualTo(WGLook.Ahead));
    }

    /// <summary>Whoever is near enough to a noise looks at who made it with open eyes, whoever has the tune, until it has been over for a little.</summary>
    [Test]
    public void TheyOpenTheirEyes()
    {
        var (now, seat) = (TimeSpan.FromSeconds(1000), new Vector2(0f, -10f));
        var visitors = new List<WGNaveVisitor>
        {
            new(seat + new Vector2(5f, 0f), Parts[0], false, -1, 6f, now),
            new(seat + new Vector2(-2f, -1f), Parts[1], false, -1),
        };
        var before = now - TimeSpan.FromSeconds(1);
        Assert.That(WGCathedralNave.Woken(seat, visitors, before, 0f, out var look), Is.True);
        Assert.That(look, Is.EqualTo(WGLook.Right), "They look at the one who was quiet.");
        Assert.That(WGCathedralNave.Lowers(seat, visitors, before), Is.EqualTo(WGLook.Right));
        Assert.That(WGCathedralNave.Woken(seat - new Vector2(3f, 0f), visitors, before, 0f, out _), Is.False, "It is heard further than it carries.");
        Assert.That(WGCathedralNave.Woken(seat, visitors, now, 0f, out look), Is.False);
        Assert.That(look, Is.EqualTo(WGLook.Ahead));
        Assert.That(WGCathedralNave.Woken(seat, visitors, now, 1f, out _), Is.True, "They all shut them at once.");
        Assert.That(WGCathedralNave.Lowers(seat, visitors, now), Is.EqualTo(WGLook.Ahead));
    }

    /// <summary>Each side of the choir has two of the four parts, and with both gone there is nobody to be heard there at all.</summary>
    [Test]
    public void SidesFallSilent()
    {
        Span<float> gains = stackalloc float[WGCathedralSong.Stems];
        WGCathedralSong.Levels(gains, WGCathedralPlace.Church, 0, 0f, 0.5f, WGChoirSides.Left);
        Assert.That(gains[(int) WGSongStem.Tenor] + gains[(int) WGSongStem.Soprano], Is.Zero);
        Assert.That(gains[(int) WGSongStem.Bass], Is.GreaterThan(0f));
        Assert.That(gains[(int) WGSongStem.Alto], Is.GreaterThan(0f));

        WGCathedralSong.Levels(gains, WGCathedralPlace.Church, 0, 0f, 0.5f, WGChoirSides.Both);
        Assert.That(gains.ToArray(), Has.All.Zero);

        WGCathedralSong.Levels(gains, WGCathedralPlace.Road, 0, 200f, 0.5f, WGChoirSides.Both);
        Assert.That(gains[(int) WGSongStem.Road], Is.GreaterThan(0f), "The road hums by itself.");
    }

    /// <summary>It is softer with each floor of the steeple and not to be heard at the top, but the alarm is.</summary>
    [Test]
    public void TheTopIsSilent()
    {
        Span<float> gains = stackalloc float[WGCathedralSong.Stems];
        var last = 1f;
        for (var floor = 1; floor <= 3; floor++)
        {
            WGCathedralSong.Levels(gains, WGCathedralPlace.Steeple, floor, 0f);
            Assert.That(gains[(int) WGSongStem.Bass], Is.InRange(0.1f, last - 0.05f), $"Floor {floor}");
            last = gains[(int) WGSongStem.Bass];
        }

        WGCathedralSong.Levels(gains, WGCathedralPlace.Steeple, 4, 0f);
        Assert.That(gains.ToArray(), Has.All.Zero);
        WGCathedralSong.Levels(gains, WGCathedralPlace.Steeple, 4, 0f, alarm: true);
        Assert.That(gains[(int) WGSongStem.Wrath], Is.GreaterThan(0.1f));
    }

    /// <summary>The fuller the church, the further it is heard.</summary>
    [Test]
    public void ItCarriesFurther()
    {
        Span<float> few = stackalloc float[WGCathedralSong.Stems];
        Span<float> many = stackalloc float[WGCathedralSong.Stems];
        WGCathedralSong.Levels(few, WGCathedralPlace.Fields, 0, 150f, 0.25f);
        WGCathedralSong.Levels(many, WGCathedralPlace.Fields, 0, 150f, 1f);
        Assert.That(many[(int) WGSongStem.Bass], Is.GreaterThan(few[(int) WGSongStem.Bass] * 1.5f));
    }

    /// <summary>Round the world it is heard whole from near it, and from nowhere near a station. Its own pocket is never without it.</summary>
    [Test]
    public void ItIsHeardFromTheSky()
    {
        Assert.That(WGCathedralSong.Near(1000f, 0f, false), Is.EqualTo(1f));
        Assert.That(WGCathedralSong.Near(4900f, 0f, false), Is.LessThan(0.01f), "A station can be that near.");
        Assert.That(WGCathedralSong.Near(5000f, 1f, false), Is.GreaterThan(0.1f), "A full church carries no further.");
        Assert.That(WGCathedralSong.Near(9000f, 1f, false), Is.Zero);
        Assert.That(WGCathedralSong.Near(9000f, 0f, true), Is.GreaterThan(0.5f), "It can't be heard from the rift.");

        var (least, most) = (Breath().Min(WGCathedralSong.Swell), Breath().Max(WGCathedralSong.Swell));
        Assert.That(most, Is.EqualTo(1f).Within(0.01f));
        Assert.That(least, Is.InRange(0.4f, 0.7f), "It falls silent between two breaths, or doesn't swell.");
    }

    /// <summary>On the world itself the whole of it from afar is never mixed in.</summary>
    [Test]
    public void TheSkyIsNotHeardOnTheGround()
    {
        Span<float> gains = stackalloc float[WGCathedralSong.Stems];
        foreach (var place in Enum.GetValues<WGCathedralPlace>())
        {
            foreach (var alarm in new[] { false, true })
            {
                WGCathedralSong.Levels(gains, place, 1, 20f, 1f, WGChoirSides.None, alarm);
                Assert.That(gains[(int) WGSongStem.Far], Is.Zero, $"{place}, alarm: {alarm}");
            }
        }
    }

    /// <summary>It goes on while the server is late, when the clock steps back a little each tick, and starts over once a replay is wound.</summary>
    [Test]
    public void ItGoesOnWhileTheServerIsLate()
    {
        var now = TimeSpan.FromMinutes(20);
        foreach (var step in new[] { -0.034, -0.002, 0, 0.016, 0.9 })
            Assert.That(WGCathedralSong.Jumped(now + TimeSpan.FromSeconds(step), now, 0.016f), Is.False, $"{step} s");
        foreach (var step in new[] { -300.0, -1.5, 1.5, 300 })
            Assert.That(WGCathedralSong.Jumped(now + TimeSpan.FromSeconds(step), now, 0.016f), Is.True, $"{step} s");
        Assert.That(WGCathedralSong.Jumped(now + TimeSpan.FromSeconds(2), now, 2f), Is.False, "A frame that took two seconds is only a slow one.");
    }

    /// <summary>The pews and the choir are inside it, the chapels, the porch and the vestry aren't.</summary>
    [Test]
    public void WhatTheNaveIs()
    {
        foreach (var at in new Vector2[] { new(0f, 8f), new(-8f, -3f), new(9f, -33f), new(0f, 30f), new(-9f, 18f), new(8f, 24f) })
            Assert.That(WGCathedralNave.Contains(at), Is.True, $"{at}");
        foreach (var at in new Vector2[] { new(0f, -38f), new(-22f, -30f), new(12f, -25f), new(19f, 14f), new(-7f, 31f), new(0f, 40f), new(-15f, 10f) })
            Assert.That(WGCathedralNave.Contains(at), Is.False, $"{at}");
    }
}
