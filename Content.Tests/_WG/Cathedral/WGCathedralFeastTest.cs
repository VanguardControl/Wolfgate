using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Cathedral.Feasts;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>Which feast a rising keeps.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralFeast))]
public sealed class WGCathedralFeastTest
{
    private static readonly Dictionary<string, bool> Feasts = new()
    {
        ["Silence"] = true, ["Lamps"] = false, ["Masks"] = true, ["Graves"] = true, ["Ashes"] = true, ["Alms"] = true, ["Names"] = false,
    };

    /// <summary>None comes a second time until all have been, and never the same twice running.</summary>
    [Test]
    public void NoneTwice([Range(1, 40)] int seed)
    {
        var kept = new List<string>();
        for (var rising = 0; rising < Feasts.Count * 2; rising++)
        {
            var next = WGCathedralFeast.Next(Feasts, kept, null, seed * 7919 + rising * 104729)!;
            if (rising == 0)
                Assert.That(Feasts[next], Is.True, $"The first of a round keeps {next}.");
            if (rising < Feasts.Count)
                Assert.That(kept, Does.Not.Contain(next));
            else
                Assert.That(next, Is.Not.EqualTo(kept[^1]));

            kept.Add(next);
        }

        Assert.That(kept.Take(Feasts.Count), Is.EquivalentTo(Feasts.Keys));
    }

    /// <summary>What somebody has asked for is what it keeps, even the first of a round, unless there is no such feast.</summary>
    [Test]
    public void WhatIsAskedFor()
    {
        Assert.That(WGCathedralFeast.Next(Feasts, new List<string>(), "Lamps", 3), Is.EqualTo("Lamps"));
        Assert.That(WGCathedralFeast.Next(Feasts, new List<string> { "Lamps" }, "Lamps", 3), Is.EqualTo("Lamps"));
        Assert.That(WGCathedralFeast.Next(Feasts, new List<string>(), "Harvest", 3), Is.Not.Null.And.Not.EqualTo("Harvest"));

        // Those of the round before wait, unless there is no other.
        for (var seed = 0; seed < 40; seed++)
        {
            Assert.That(WGCathedralFeast.Next(Feasts, new List<string>(), null, seed, new[] { "Lamps" }), Is.Not.Null.And.Not.EqualTo("Lamps"));
        }

        Assert.That(WGCathedralFeast.Next(Feasts, new List<string>(), null, 1, new List<string>(Feasts.Keys)), Is.Not.Null);
    }

    /// <summary>With no feasts there is none, and with one it is always that.</summary>
    [Test]
    public void OneOrNone()
    {
        Assert.That(WGCathedralFeast.Next(new Dictionary<string, bool>(), new List<string>(), null, 1), Is.Null);
        var one = new Dictionary<string, bool> { ["Masks"] = true };
        Assert.That(WGCathedralFeast.Next(one, new List<string> { "Masks" }, null, 1), Is.EqualTo("Masks"));
    }
}
