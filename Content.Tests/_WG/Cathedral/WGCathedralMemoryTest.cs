using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Memory;
using Content.Shared._WG.Cathedral.Land;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>What the Shard remembers of a round, and whom it knows by sight.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralMemory))]
[TestOf(typeof(WGFaceTally))]
public sealed class WGCathedralMemoryTest
{
    /// <summary>What is written down is read back, and no more of it than is kept.</summary>
    [Test]
    public void ThereAndBack()
    {
        var memory = new WGCathedralMemory { Pews = 74, Precentor = "Ada Marsh", Said = ("Bo Reed", "Well: is that everybody?") };
        memory.Broken.Add(WGCathedralChapelKind.Belfry);
        memory.Turned.Add(WGCathedralChapelKind.Cells);
        memory.Feast.AddRange(new[] { "A", "B", "C", "D" });
        memory.Faces.AddRange(new[] { "One", "Two", "Three", "Four" });

        memory.Ships.AddRange(new[] { ("NCV Seven: Again", "27 December"), ("ISV Late Supper", "3 May") });

        var read = WGCathedralMemory.Read(memory.Write());
        Assert.Multiple(() =>
        {
            Assert.That(read.Broken, Is.EqualTo(memory.Broken));
            Assert.That(read.Turned, Is.EqualTo(memory.Turned));
            Assert.That(read.Feast, Is.EqualTo(new[] { "B", "C", "D" }));
            Assert.That(read.Faces, Is.EqualTo(new[] { "One", "Two", "Three" }));
            Assert.That(read.Ships, Is.EqualTo(memory.Ships));
            Assert.That(read.Pews, Is.EqualTo(74));
            Assert.That(read.Precentor, Is.EqualTo("Ada Marsh"));
            Assert.That(read.Said, Is.EqualTo(("Bo Reed", "Well: is that everybody?")));
        });
    }

    /// <summary>A line that says nothing does nothing.</summary>
    [Test]
    public void Nonsense()
    {
        var read = WGCathedralMemory.Read(new List<(string, string)>
        {
            ("chapel-broken", "Nowhere"), ("chapel-broken", "3"), ("chapel-turned", ""), ("pews", "many"), ("precentor", ""), ("weather", "fair"), ("said", "nobody"),
        });
        Assert.That(read.Broken, Is.Empty);
        Assert.That(read.Turned, Is.Empty);
        Assert.That(read.Precentor, Is.Null);
        Assert.That(read.Said, Is.Null);
        Assert.That(read.Seats, Is.EqualTo(30));
        Assert.That(WGCathedralMemory.Read(new[] { ("pews", "9999") }).Pews, Is.LessThanOrEqualTo(120));
    }

    /// <summary>A quarter of what was over the ordinary number carries on, never less than it and never a full church.</summary>
    [TestCase(0, 30)]
    [TestCase(30, 30)]
    [TestCase(50, 35)]
    [TestCase(110, 50)]
    [TestCase(120, 50)]
    public void Seats(int pews, int seats)
    {
        Assert.That(new WGCathedralMemory { Pews = pews }.Seats, Is.EqualTo(seats));
    }

    /// <summary>The worst three are known, and nobody for a scuffle.</summary>
    [Test]
    public void TheWorst()
    {
        var known = WGFaceTally.Worst(new[] { ("a", 19f), ("b", 25f), ("c", 80f), ("d", 20f), ("e", 41f) });
        Assert.That(known, Is.EqualTo(new[] { "c", "e", "b" }));
        Assert.That(WGFaceTally.Worst(Enumerable.Empty<(string, float)>()), Is.Empty);
        // Four of its people, one chapel or one Keystone is enough.
        Assert.That(4 * WGFaceTally.Pilgrim, Is.GreaterThanOrEqualTo(WGFaceTally.Known));
        Assert.That(WGFaceTally.Chapel, Is.GreaterThanOrEqualTo(WGFaceTally.Known));
        Assert.That(WGFaceTally.Keystone, Is.GreaterThanOrEqualTo(WGFaceTally.Known));
    }
}
