using System;
using Content.Shared._WG.NetTraffic;
using Content.Shared._WG.Psionics;
using Content.Shared.Eye;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>The arithmetic of Holds: what a psion can carry, how they draw and lose it, and what borrowing costs.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicHolds))]
public sealed class WGPsionicHoldsTest
{
    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 3)]
    [TestCase(3, 4)]
    [TestCase(4, 6)]
    public void CapacityFollowsDepth(int depth, int capacity)
    {
        Assert.That(WGPsionicHolds.Capacity(depth), Is.EqualTo(capacity));
    }

    [Test]
    public void RanksNeverTakeDepthAway()
    {
        var (primary, secondary) = WGPsionicRanks.Depths(0);
        Assert.That((primary, secondary), Is.EqualTo((0, 0)), "a latent has no depth.");
        for (var rank = 1; rank <= WGPsionicRanks.Max; rank++)
        {
            var (nextPrimary, nextSecondary) = WGPsionicRanks.Depths(rank);
            Assert.That(nextPrimary + nextSecondary, Is.EqualTo(primary + secondary + 1), $"rank {rank} should add one depth.");
            Assert.That(nextPrimary, Is.GreaterThanOrEqualTo(primary));
            Assert.That(nextSecondary, Is.GreaterThanOrEqualTo(secondary));
            (primary, secondary) = (nextPrimary, nextSecondary);
        }

        Assert.That((primary, secondary), Is.EqualTo((4, 2)), "the last rank is the full hex.");
    }

    [Test]
    public void SpendingNeverBorrowsUnasked()
    {
        var holds = 2;
        var debt = 0;
        Assert.That(WGPsionicHolds.TrySpend(ref holds, ref debt, 3, false, 2, out var borrowed), Is.False);
        Assert.That((holds, debt, borrowed), Is.EqualTo((2, 0, 0)), "a refused power changed what the psion holds.");

        Assert.That(WGPsionicHolds.TrySpend(ref holds, ref debt, 2, false, 2, out borrowed), Is.True);
        Assert.That((holds, debt, borrowed), Is.EqualTo((0, 0, 0)));
    }

    [Test]
    public void OverdrawBorrowsUpToItsLimit()
    {
        var holds = 1;
        var debt = 0;
        Assert.That(WGPsionicHolds.TrySpend(ref holds, ref debt, 3, true, 2, out var borrowed), Is.True);
        Assert.That((holds, debt, borrowed), Is.EqualTo((0, 2, 2)));

        Assert.That(WGPsionicHolds.TrySpend(ref holds, ref debt, 1, true, 2, out borrowed), Is.False, "borrowed past the limit.");
        Assert.That((holds, debt, borrowed), Is.EqualTo((0, 2, 0)));
    }

    [Test]
    public void DebtIsPaidBeforeAnEdgeLights()
    {
        var holds = 0;
        var debt = 2;
        WGPsionicHolds.Draw(ref holds, ref debt, 3);
        WGPsionicHolds.Draw(ref holds, ref debt, 3);
        Assert.That((holds, debt), Is.EqualTo((0, 0)));
        for (var i = 0; i < 5; i++)
        {
            WGPsionicHolds.Draw(ref holds, ref debt, 3);
        }

        Assert.That(holds, Is.EqualTo(3), "drew past capacity.");
        Assert.That(WGPsionicHolds.CanDraw(holds, debt, 3), Is.False);
    }

    [Test]
    public void QuietDrawsAndNoiseDoesNot()
    {
        const float seconds = 4f;
        const float ceiling = 0.3f;
        Assert.That(WGPsionicHolds.DrawRate(0f, 1f, seconds, ceiling), Is.EqualTo(0.25f).Within(0.001f));
        Assert.That(WGPsionicHolds.DrawRate(0.15f, 1f, seconds, ceiling), Is.EqualTo(0.125f).Within(0.001f));
        Assert.That(WGPsionicHolds.DrawRate(0.3f, 1f, seconds, ceiling), Is.Zero);
        Assert.That(WGPsionicHolds.DrawRate(0f, 1f, seconds, ceiling, 2f), Is.EqualTo(0.5f).Within(0.001f), "sunk draws twice as fast.");
    }

    [Test]
    public void AWeakFieldMakesTheSamePlaceLouder()
    {
        const float loudness = 0.1f;
        var central = WGPsionicHolds.Felt(loudness, 1f);
        var coda = WGPsionicHolds.Felt(loudness, 0.25f);
        Assert.That(coda, Is.EqualTo(central * 4f).Within(0.001f));
        Assert.That(WGPsionicHolds.DrawRate(central, 1f, 4f, 0.3f), Is.GreaterThan(0f));
        Assert.That(WGPsionicHolds.DrawRate(coda, 0.25f, 4f, 0.3f), Is.Zero, "a murmur should stop a psion drawing where the field is weak.");
    }

    [Test]
    public void HoldsSlipOnlyAboveTheFloor()
    {
        Assert.That(WGPsionicHolds.SlipRate(0.05f, 10f, 0.1f), Is.Zero);
        Assert.That(WGPsionicHolds.SlipRate(1f, 10f, 0.1f), Is.EqualTo(0.1f).Within(0.001f), "a hard firefight takes an edge every ten seconds.");
        Assert.That(WGPsionicHolds.Quiet(0f, 0.3f, 0.1f), Is.EqualTo(WGPsionicQuiet.Silent));
        Assert.That(WGPsionicHolds.Quiet(0.05f, 0.3f, 0.1f), Is.EqualTo(WGPsionicQuiet.Quiet));
        Assert.That(WGPsionicHolds.Quiet(0.2f, 0.3f, 0.1f), Is.EqualTo(WGPsionicQuiet.Murmur));
        Assert.That(WGPsionicHolds.Quiet(0.5f, 0.3f, 0.1f), Is.EqualTo(WGPsionicQuiet.Loud));
    }

    /// <summary>The Undertow's layer is kept outside VisibilityFlags. If upstream ever takes the bit, this says so.</summary>
    [Test]
    public void TheUndertowLayerIsNobodyElses()
    {
        foreach (var flag in Enum.GetValues<VisibilityFlags>())
        {
            Assert.That((int) flag & WGPsionics.UndertowLayer, Is.Zero, $"VisibilityFlags.{flag} uses the Undertow's bit.");
        }

        Assert.That(WGNetTraffic.NeverSentLayer & WGPsionics.UndertowLayer, Is.Zero, "what nobody is ever sent shares the Undertow's bit.");
    }
}
