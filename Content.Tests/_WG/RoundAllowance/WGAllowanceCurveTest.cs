using Content.Server._WG.Contracts;
using Content.Server._WG.RoundAllowance;
using NUnit.Framework;

namespace Content.Tests._WG.RoundAllowance;

/// <summary>The steps pay falls off in over a round, and those of repeated delivery contracts.</summary>
[TestFixture]
[TestOf(typeof(WGAllowanceCurve))]
public sealed class WGAllowanceCurveTest
{
    private static readonly WGAllowanceCurve Player = new(2_000_000, 0.5f, 0.1f);

    [TestCase(1_900_000, 1_900_000)]
    [TestCase(2_000_000, 2_000_000)]
    [TestCase(3_000_000, 2_500_000)]
    [TestCase(4_000_000, 3_000_000)]
    [TestCase(10_000_000, 3_600_000)]
    public void StepsPayFullThenHalfThenATenth(long earned, long paid)
    {
        Assert.That(Player.Total(earned), Is.EqualTo(paid));
        Assert.That(Player.Pay(0, earned), Is.EqualTo(paid));
    }

    /// <summary>Cutting a payment up gains nothing, whatever the pieces.</summary>
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(33_333)]
    [TestCase(1_499_999)]
    public void PiecesPayWhatTheWholeDoes(long piece)
    {
        const long whole = 4_200_000;
        // One-thaler pieces only over the last step's edge, or it takes forever.
        var counted = piece < 100 ? 3_999_000 : 0L;
        var start = counted;
        var paid = 0L;
        while (counted < whole)
        {
            var amount = System.Math.Min(piece, whole - counted);
            if (piece < 100 && counted > 4_001_000)
                amount = whole - counted;
            paid += Player.Pay(counted, amount);
            counted += amount;
        }

        Assert.That(paid, Is.EqualTo(Player.Total(whole) - Player.Total(start)));
    }

    /// <summary>A sale shared by a crew pays the same bit by bit as at once, whatever limits it on the way.</summary>
    [TestCase(1_000)]
    [TestCase(77_777)]
    [TestCase(400_000)]
    public void FlowPaysTheSameInPieces(int piece)
    {
        const int whole = 4_000_000;
        var crew = new WGAllowanceCurve(3_000_000, 0.5f, 0.1f);
        var paid = 0.0;
        for (var done = 0; done < whole; done += piece)
        {
            paid += Flow(done, System.Math.Min(piece, whole - done));
        }

        Assert.That(paid, Is.EqualTo(Flow(0, whole)).Within(1.0));

        // Two members in even parts, one of whom made 1.9 million before, in a crew that made 2.5.
        double Flow(int done, int amount)
        {
            return WGAllowanceCurve.Flow(amount, Player, new[] { (done / 2L, 0.5), (1_900_000 + done / 2L, 0.5) },
                new[] { (2_500_000L + done, crew) });
        }
    }

    /// <summary>One account alone is paid by its own curve, and a crew further along lowers that.</summary>
    [Test]
    public void FlowTakesTheLowerLimit()
    {
        var crew = new WGAllowanceCurve(3_000_000, 0.5f, 0.1f);
        var alone = new[] { (0L, 1.0) };
        Assert.Multiple(() =>
        {
            Assert.That(WGAllowanceCurve.Flow(3_000_000, Player, alone, System.Array.Empty<(long, WGAllowanceCurve)>()), Is.EqualTo(2_500_000).Within(0.01));
            Assert.That(WGAllowanceCurve.Flow(1_000_000, Player, alone, new[] { (3_000_000L, crew) }), Is.EqualTo(500_000).Within(0.01));
            Assert.That(WGAllowanceCurve.Flow(1_000_000, Player, alone, new[] { (2_600_000L, crew) }), Is.EqualTo(700_000).Within(0.01));
        });
    }

    [Test]
    public void StandingSaysWhatIsLeft()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Player.Left(0), Is.EqualTo(2_000_000));
            Assert.That(Player.Left(500_000), Is.EqualTo(1_500_000));
            Assert.That(Player.Left(2_000_000), Is.EqualTo(2_000_000));
            Assert.That(Player.Left(3_500_000), Is.EqualTo(500_000));
            Assert.That(Player.Left(4_000_000), Is.Null);
            Assert.That(Player.Percent(Player.StepAt(1_999_999)), Is.EqualTo(100));
            Assert.That(Player.Percent(Player.StepAt(2_000_000)), Is.EqualTo(50));
            Assert.That(Player.Percent(Player.StepAt(4_000_000)), Is.EqualTo(10));
        });
    }

    [Test]
    public void NoStepIsNoLimit()
    {
        var free = new WGAllowanceCurve(0, 0.5f, 0.1f);
        Assert.That(free.Pay(50_000_000, 9_000_000), Is.EqualTo(9_000_000));
        Assert.That(free.Left(50_000_000), Is.Null);
        Assert.That(free.StepAt(50_000_000), Is.Zero);
    }

    /// <summary>Three in full, then 15% less each time, down to a quarter.</summary>
    [TestCase(0, 1f)]
    [TestCase(2, 1f)]
    [TestCase(3, 0.85f)]
    [TestCase(4, 0.7f)]
    [TestCase(7, 0.25f)]
    [TestCase(200, 0.25f)]
    public void RepeatedDeliveriesFallOff(int done, float share)
    {
        Assert.That(WGContractSystem.RepeatShare(done, 3, 0.15f, 0.25f), Is.EqualTo(share).Within(0.0001f));
    }
}
