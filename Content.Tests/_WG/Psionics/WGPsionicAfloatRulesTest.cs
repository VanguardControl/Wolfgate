using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared._WG.Psionics.Kinesis;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>How much an Esper keeps afloat at each power level, and how a Surge fits the way ahead.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicAfloatRules))]
public sealed class WGPsionicAfloatRulesTest
{
    [Test]
    public void EveryoneGrowsAndKinesisGrowsFurther()
    {
        int[] everyone = { 1, 1, 1, 1, 2, 2, 2 };
        int[] first = { 1, 1, 2, 2, 3, 3, 4 };
        int[] second = { 1, 1, 1, 1, 2, 3, 3 };
        Assert.Multiple(() =>
        {
            for (var rank = 0; rank <= WGPsionicRanks.Max; rank++)
            {
                var (primary, secondary) = WGPsionicRanks.Depths(rank);
                Assert.That(WGPsionicAfloatRules.Slots(rank, 0, 0), Is.EqualTo(everyone[rank]), $"anyone at {rank}");
                Assert.That(WGPsionicAfloatRules.Slots(rank, primary, 0), Is.EqualTo(first[rank]), $"Kinesis first at {rank}");
                Assert.That(WGPsionicAfloatRules.Slots(rank, 0, secondary), Is.EqualTo(second[rank]), $"Kinesis second at {rank}");
            }

            Assert.That(WGPsionicAfloatRules.Spots, Has.Length.EqualTo(WGPsionicAfloatRules.MostSlots));
            Assert.That(WGPsionicAfloatRules.Largest(3, 0, 0).Id, Is.EqualTo("Normal"));
            Assert.That(WGPsionicAfloatRules.Largest(6, 0, 0).Id, Is.EqualTo("Large"));
            Assert.That(WGPsionicAfloatRules.Largest(3, 2, 0).Id, Is.EqualTo("Large"));
            Assert.That(WGPsionicAfloatRules.Largest(4, 0, 1).Id, Is.EqualTo("Huge"));
            Assert.That(WGPsionicAfloatRules.Largest(6, 4, 0).Id, Is.EqualTo("Ginormous"));
        });
    }

    [Test]
    public void ASurgeMovesOverToFillACorridor()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGPsionicSurgeShape.Shift(3f, 3f), Is.Zero, "In the open it goes straight ahead.");
            Assert.That(WGPsionicSurgeShape.Shift(1.5f, 1.5f), Is.Zero.Within(0.001f));
            Assert.That(WGPsionicSurgeShape.Shift(0.5f, 2.5f), Is.EqualTo(-1f).Within(0.001f), "Along the left wall.");
            Assert.That(WGPsionicSurgeShape.Shift(2.5f, 0.5f), Is.EqualTo(1f).Within(0.001f), "Along the right wall.");
            Assert.That(WGPsionicSurgeShape.Shift(0.5f, 0.5f), Is.Zero, "In a corridor one tile wide.");
            Assert.That(WGPsionicSurgeShape.Middle(0), Is.EqualTo(-1.25f));
            Assert.That(WGPsionicSurgeShape.Middle(WGPsionicSurgeShape.Lanes - 1), Is.EqualTo(1.25f));
        });
    }

    [Test]
    public void EachLaneEndsAtItsWall()
    {
        var wave = new WGPsionicSurgeComponent { Length = 8f };
        wave.Reaches.AddRange(new[] { 8f, 8f, 8f, 8f, 8f, 3f });
        Assert.Multiple(() =>
        {
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, 4f, 3.9f), Is.False, "It isn't there yet.");
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, 4f, 4.1f));
            Assert.That(WGPsionicSurgeShape.Reached(wave, 1.25f, 5f, 8f), Is.False, "It went through a wall.");
            Assert.That(WGPsionicSurgeShape.Reached(wave, 2f, 4f, 8f), Is.False, "It is three tiles wide.");
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, -1f, 8f), Is.False, "It went backwards.");
            wave.Ebb = true;
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, 7f, 0.5f), Is.False);
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, 7f, 1.1f), "An Ebb begins at the far end.");
            Assert.That(WGPsionicSurgeShape.Reached(wave, 0f, 1f, 1.1f), Is.False);
        });
    }
}
