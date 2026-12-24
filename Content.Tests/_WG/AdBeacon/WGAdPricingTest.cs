using Content.Shared._WG.AdBeacon;
using NUnit.Framework;

namespace Content.Tests._WG.AdBeacon;

/// <summary>What an advert costs for each ship at the default rates.</summary>
[TestFixture]
[TestOf(typeof(WGAdPricing))]
public sealed class WGAdPricingTest
{
    private const string Burgers = "Burgers! 500 thay each";

    private static readonly WGAdRates Rates = new(1f, 50, 5f, 500f, 3000f, 3f);

    [TestCase(Burgers, 19)]
    [TestCase("", 0)]
    [TestCase(" \t\n ", 0)]
    [TestCase("a b", 2)]
    public void OnlyCharactersThatAreNotWhitespaceCost(string text, int expected)
    {
        Assert.That(WGAdPricing.Price(text, Rates.BaseRange, Rates), Is.EqualTo(expected));
    }

    [TestCase(49, 49)]
    [TestCase(50, 50)]
    [TestCase(51, 55)]
    [TestCase(200, 800)]
    public void CharactersPastTheFirstFiftyCostMore(int characters, int expected)
    {
        Assert.That(WGAdPricing.Price(new string('a', characters), Rates.BaseRange, Rates), Is.EqualTo(expected));
    }

    [TestCase(0f, 19)]
    [TestCase(500f, 19)]
    [TestCase(1750f, 38)]
    [TestCase(3000f, 57)]
    [TestCase(9000f, 57)]
    public void RangeRaisesThePriceEvenly(float range, int expected)
    {
        Assert.That(WGAdPricing.Price(Burgers, range, Rates), Is.EqualTo(expected));
    }

    [Test]
    public void WholePricesAreNotRoundedUp()
    {
        var rates = Rates with { PerCharacter = 0.1f };
        Assert.That(WGAdPricing.Price(new string('a', 30), rates.BaseRange, rates), Is.EqualTo(3));
    }
}
