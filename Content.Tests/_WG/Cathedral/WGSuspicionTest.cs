using System;
using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Laws;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>What the Shard's people make of a visitor comes to what the design says it should.</summary>
[TestFixture]
[TestOf(typeof(WGSuspicion))]
public sealed class WGSuspicionTest
{
    private const WGConduct Plain = WGConduct.Walks | WGConduct.Shod;

    /// <summary>What a watcher makes of somebody after so many seconds in its sight.</summary>
    private static float Sum(WGConduct conduct, float seconds, bool beadle, float distance = 5f, float from = 0f)
    {
        var value = from;
        for (var t = 0f; t < seconds; t += 0.5f)
            value = WGSuspicion.After(value, WGSuspicion.Seen(conduct, distance, beadle), 0.5f);
        return value;
    }

    /// <summary>Past a patrol met head on is four seconds, in at a chapel's door eight.</summary>
    [TestCase(Plain, 12f, 24f)]
    [TestCase(Plain | WGConduct.Rides, 72f, 100f)]
    [TestCase(WGConduct.Mech | WGConduct.Robed, 100f, 100f)]
    [TestCase(Plain | WGConduct.Armoured, 36f, 72f)]
    [TestCase(Plain | WGConduct.Bleeds, 32f, 64f)]
    [TestCase(Plain | WGConduct.Armed, 80f, 100f)]
    [TestCase(Plain | WGConduct.Robed, 8f, 16f)]
    [TestCase(WGConduct.Walks | WGConduct.Robed, 0f, 0f)]
    public void OnTheRoad(WGConduct conduct, float patrol, float door)
    {
        Assert.Multiple(() =>
        {
            Assert.That(Sum(conduct, 4f, true), Is.EqualTo(patrol).Within(0.01f));
            Assert.That(Sum(conduct, 8f, true), Is.EqualTo(door).Within(0.01f));
        });
    }

    /// <summary>A pilgrim whose eyes have just opened shuts them in ten seconds over somebody who stands still with empty hands.</summary>
    [Test]
    public void StandingStillHelps()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Sum(WGConduct.Shod, 10f, false, from: 34f), Is.LessThan(WGSuspicion.Settled));
            Assert.That(Sum(WGConduct.Shod | WGConduct.Robed, 10f, false, from: 34f), Is.LessThan(WGSuspicion.Settled), "Not in a robe over shoes.");
            Assert.That(Sum(WGConduct.Shod, 10f, true, from: 20f), Is.EqualTo(30f).Within(0.01f), "A beadle still wonders.");
            Assert.That(Sum(WGConduct.Shod | WGConduct.Armed, 5f, true), Is.GreaterThan(WGSuspicion.Hunted));
        });
    }

    /// <summary>A line names somebody by any part of their name that is a word of its own in it.</summary>
    [TestCase("Ostrander still owes me for the fuel.", true)]
    [TestCase("ask vera, she's got the key", true)]
    [TestCase("De is only a bit of a name.", false)]
    [TestCase("Veranda lights are out.", false)]
    [TestCase("", false)]
    public void SaysWhoItIsAbout(string line, bool names)
    {
        Assert.That(WGCathedralNewsSystem.Names(line, "Vera de Ostrander"), Is.EqualTo(names));
    }

    /// <summary>Whoever is where they are kept a place, or has their eyes shut and is not too near, is nobody.</summary>
    [Test]
    public void ThereAreWaysNotToBeSeen()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGSuspicion.Seen(Plain | WGConduct.InLine, 2f, true), Is.LessThan(0f));
            Assert.That(WGSuspicion.Seen(Plain | WGConduct.InLine | WGConduct.Armed, 2f, true), Is.GreaterThan(0f), "Not with a gun out.");
            Assert.That(WGSuspicion.Seen(Plain | WGConduct.EyesShut, 8f, true), Is.LessThan(0f));
            Assert.That(WGSuspicion.Seen(Plain | WGConduct.EyesShut, 4f, true), Is.GreaterThan(0f));
            Assert.That(WGSuspicion.Seen(Plain | WGConduct.Dark, 8f, true), Is.Zero);
            Assert.That(WGSuspicion.Seen(Plain, 8f, true), Is.GreaterThan(0f));
            Assert.That(WGSuspicion.Seen(Plain & ~WGConduct.Walks, 8f, true), Is.GreaterThan(0f), "A beadle doesn't come to ask.");
            Assert.That(WGSuspicion.Seen(Plain & ~WGConduct.Walks, 8f, false), Is.LessThan(0f), "Standing still doesn't help with those who never ask.");
            Assert.That(WGSuspicion.Seen(WGConduct.Animal, 2f, true), Is.Zero, "They mind an animal.");
        });
    }

    /// <summary>Nobody hears a walk. A run is heard further off in shoes than without.</summary>
    [Test]
    public void WhatIsHeard()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGSuspicion.Heard(Plain).Rate, Is.Zero);
            Assert.That(WGSuspicion.Heard(WGConduct.Animal).Rate, Is.Zero);
            Assert.That(WGSuspicion.Heard(WGConduct.Runs | WGConduct.Shod).Reach, Is.GreaterThan(WGSuspicion.Heard(WGConduct.Runs).Reach));
            Assert.That(WGSuspicion.Heard(Plain | WGConduct.Armoured).Rate, Is.GreaterThan(0f));
            Assert.That(WGSuspicion.After(0f, WGSuspicion.Heard(WGConduct.Runs).Rate, 3f), Is.GreaterThan(WGSuspicion.Stranger), "Eyes open within three seconds.");
        });
    }

    /// <summary>One volley every four seconds, and the lanterns dip in the second before it.</summary>
    [Test]
    public void VolleysKeepTime()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGVolley.Now(TimeSpan.FromSeconds(400.1)));
            Assert.That(WGVolley.Now(TimeSpan.FromSeconds(401)), Is.False);
            Assert.That(WGVolley.Next(TimeSpan.FromSeconds(401)), Is.EqualTo(TimeSpan.FromSeconds(404)));
            Assert.That(WGVolley.Next(TimeSpan.FromSeconds(400)), Is.EqualTo(TimeSpan.FromSeconds(404)));
            Assert.That(WGVolley.Now(WGVolley.Next(TimeSpan.FromSeconds(403.9))));
            Assert.That(WGVolley.Lantern(TimeSpan.FromSeconds(403.5)), Is.LessThan(0.5f));
            Assert.That(WGVolley.Lantern(TimeSpan.FromSeconds(401)), Is.EqualTo(1f));
        });
    }
}
