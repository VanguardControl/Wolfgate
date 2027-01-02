using System.Collections.Generic;
using Content.Shared._WG.Savings;
using NUnit.Framework;

namespace Content.Tests._WG.Savings;

/// <summary>Checks what a savings balance earns in a round.</summary>
[TestFixture]
[TestOf(typeof(WGSavingsInterestPrototype))]
public sealed class WGSavingsInterestTest
{
    private static readonly WGSavingsInterestPrototype Interest = new()
    {
        Steps = new List<WGSavingsInterestStep>
        {
            new() { UpTo = 1_000_000, Rate = 0.04 },
            new() { UpTo = 5_000_000, Rate = 0.02 },
        },
        MaxBalance = 10_000_000,
    };

    [TestCase(0, 0, TestName = "NothingEarnsNothing")]
    [TestCase(-500, 0, TestName = "ANegativeBalanceEarnsNothing")]
    [TestCase(24, 0, TestName = "ATinyBalanceRoundsDownToNothing")]
    [TestCase(25, 1, TestName = "TheSmallestBalanceThatEarns")]
    [TestCase(500_000, 20_000, TestName = "TheFirstStepEarnsFourPercent")]
    [TestCase(1_000_000, 40_000, TestName = "TheFirstStepEarnsInFull")]
    [TestCase(3_000_000, 80_000, TestName = "OnlyWhatIsAboveTheFirstStepEarnsTwoPercent")]
    [TestCase(5_000_000, 120_000, TestName = "BothStepsEarnInFull")]
    [TestCase(8_000_000, 120_000, TestName = "NothingAboveTheLastStepEarns")]
    [TestCase(9_900_000, 100_000, TestName = "InterestStopsAtTheMaxBalance")]
    [TestCase(10_000_000, 0, TestName = "AFullAccountEarnsNothing")]
    [TestCase(15_000_000, 0, TestName = "AnAccountOverTheMaxEarnsNothing")]
    public void InterestOn(long balance, long expected)
    {
        Assert.That(Interest.InterestOn(balance), Is.EqualTo(expected));
    }

    [TestCase(0, 10_000_000, TestName = "AnEmptyAccountHasRoomForTheMax")]
    [TestCase(9_900_000, 100_000, TestName = "RoomIsWhatIsLeftToTheMax")]
    [TestCase(10_000_000, 0, TestName = "AFullAccountHasNoRoom")]
    [TestCase(15_000_000, 0, TestName = "AnAccountOverTheMaxHasNoRoom")]
    public void Room(long balance, long expected)
    {
        Assert.That(Interest.Room(balance), Is.EqualTo(expected));
    }

    [Test]
    public void TheMostARoundPays()
    {
        Assert.That(Interest.MostInterest(), Is.EqualTo(120_000));
    }

    [Test]
    public void InterestCompounds()
    {
        long balance = 1_000_000;
        for (var round = 0; round < 3; round++)
        {
            balance += Interest.InterestOn(balance);
        }

        // 1,040,000, then 1,080,800, then 1,122,416.
        Assert.That(balance, Is.EqualTo(1_122_416), "Three rounds didn't compound.");
    }
}
