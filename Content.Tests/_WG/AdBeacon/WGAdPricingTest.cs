using Content.Shared._WG.AdBeacon;
using NUnit.Framework;

namespace Content.Tests._WG.AdBeacon;

/// <summary>What an advert costs for each recipient at the default rates.</summary>
[TestFixture]
[TestOf(typeof(WGAdPricing))]
public sealed class WGAdPricingTest
{
    private const string Burgers = "Burgers! 500 thay each";

    private static readonly WGAdRates Ships = new(1f, 50, 5f, 500f, 3000f, 3f);
    private static readonly WGAdRates People = new(1f, 50, 5f, 100f, 200f, 2f);

    [TestCase(Burgers, 19)]
    [TestCase("", 0)]
    [TestCase(" \t\n ", 0)]
    [TestCase("a b", 2)]
    public void OnlyCharactersThatAreNotWhitespaceCost(string text, int expected)
    {
        Assert.That(WGAdPricing.Price(text, Ships.BaseRange, Ships), Is.EqualTo(expected));
    }

    [TestCase(49, 49)]
    [TestCase(50, 50)]
    [TestCase(51, 55)]
    [TestCase(200, 800)]
    public void CharactersPastTheFirstFiftyCostMore(int characters, int expected)
    {
        Assert.That(WGAdPricing.Price(new string('a', characters), Ships.BaseRange, Ships), Is.EqualTo(expected));
    }

    [TestCase(0f, 19)]
    [TestCase(500f, 19)]
    [TestCase(1750f, 38)]
    [TestCase(3000f, 57)]
    [TestCase(9000f, 57)]
    public void ShipRangeRaisesThePriceEvenly(float range, int expected)
    {
        Assert.That(WGAdPricing.Price(Burgers, range, Ships), Is.EqualTo(expected));
    }

    [TestCase(100f, 19)]
    [TestCase(150f, 29)]
    [TestCase(200f, 38)]
    public void PeopleRangeRaisesThePriceEvenly(float range, int expected)
    {
        Assert.That(WGAdPricing.Price(Burgers, range, People), Is.EqualTo(expected));
    }

    [Test]
    public void WholePricesAreNotRoundedUp()
    {
        var rates = Ships with { PerCharacter = 0.1f };
        Assert.That(WGAdPricing.Price(new string('a', 30), rates.BaseRange, rates), Is.EqualTo(3));
    }
}
