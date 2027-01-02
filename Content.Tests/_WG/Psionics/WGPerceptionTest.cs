using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

[TestFixture]
[TestOf(typeof(WGPerception))]
public sealed class WGPerceptionTest
{
    [TestCase(0f, 0f, WGFieldBand.None)]
    [TestCase(1f, float.PositiveInfinity, WGFieldBand.None)]
    [TestCase(float.NaN, 100f, WGFieldBand.None)]
    [TestCase(24f, 100f, WGFieldBand.None)]
    [TestCase(25f, 100f, WGFieldBand.Damage)]
    [TestCase(149f, 200f, WGFieldBand.Damage)]
    [TestCase(150f, 200f, WGFieldBand.Critical)]
    public void DamageBands(float damage, float limit, WGFieldBand expected)
    {
        Assert.That(WGPerception.Condition(damage, limit), Is.EqualTo(expected));
    }

    [Test]
    public void EmptySpaceAndUnspecifiedPowersStayAvailable()
    {
        foreach (var hint in System.Enum.GetValues<WGPowerContext>())
            Assert.That(WGPerception.Matches(hint, WGCursorKind.Empty), Is.True);
        foreach (var cursor in System.Enum.GetValues<WGCursorKind>())
            Assert.That(WGPerception.Matches(WGPowerContext.Any, cursor), Is.True);
    }

    [TestCase(WGPowerContext.Movable, WGCursorKind.Loose, true)]
    [TestCase(WGPowerContext.Movable, WGCursorKind.Person, true)]
    [TestCase(WGPowerContext.Movable, WGCursorKind.Structure, false)]
    [TestCase(WGPowerContext.Equipment, WGCursorKind.Person, false)]
    [TestCase(WGPowerContext.Fixture, WGCursorKind.Structure, true)]
    [TestCase(WGPowerContext.Fixture, WGCursorKind.Machine, true)]
    [TestCase(WGPowerContext.Person, WGCursorKind.Machine, false)]
    [TestCase(WGPowerContext.Point, WGCursorKind.Person, true)]
    [TestCase(WGPowerContext.Point, WGCursorKind.Loose, true)]
    [TestCase(WGPowerContext.Point, WGCursorKind.Machine, true)]
    [TestCase(WGPowerContext.Point, WGCursorKind.Structure, true)]
    public void VisibleContext(WGPowerContext hint, WGCursorKind cursor, bool visible)
    {
        Assert.That(WGPerception.Matches(hint, cursor), Is.EqualTo(visible));
    }

    [Test]
    public void ExchangeConservesEnergyAndStopsAtEquilibrium()
    {
        var hot = 90_000;
        var cold = 20_000;
        foreach (var expected in new[] { 20_000, 15_000, 0 })
        {
            var transfer = WGPerception.Transfer(hot, cold);
            Assert.That(transfer, Is.EqualTo(expected));
            cold += transfer;
            hot -= transfer;
            Assert.That(hot + cold, Is.EqualTo(110_000));
            Assert.That(cold, Is.LessThanOrEqualTo(hot));
        }

        Assert.That(WGPerception.Transfer(20_000, 25_000), Is.Zero);
        Assert.That(WGPerception.Transfer(int.MaxValue, 0), Is.Zero);
        Assert.That(WGPerception.Transfer(500, -1), Is.Zero);
    }

    [Test]
    public void VacuumAndPersonalNoiseAreIndependent()
    {
        var quiet = WGPerception.Background(0, 0, false, WGFieldBand.None);
        Assert.That(quiet, Is.Zero);
        var signal = WGPerception.Background(0, 2, true, WGFieldBand.Vibration);
        Assert.That(signal, Is.EqualTo(52));
        Assert.That(WGPerception.Personal(signal, 80), Is.EqualTo(92));
        Assert.That(WGPerception.Personal(signal, 100), Is.EqualTo(100));
        Assert.That(WGPerception.Background(100, 4, true, WGFieldBand.All), Is.EqualTo(100));
        Assert.That(WGPerception.Background(0, null, false, WGFieldBand.Power | WGFieldBand.Magnetic),
            Is.EqualTo(WGPerception.Background(0, null, false, WGFieldBand.Power)));
    }

    [Test]
    public void QuickCastRequiresAnAffordableSafeItem()
    {
        var power = new WGPsionicPowerPrototype { Cost = 1 };
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Loose, false, 1), Is.False);
        power.QuickItem = true;
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Loose, false, 1), Is.True);
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Loose, true, 1), Is.False);
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Loose, false, 0), Is.False);
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Person, false, 1), Is.False);
        power.Hostile = true;
        Assert.That(WGPerception.QuickItem(power, WGCursorKind.Loose, false, 1), Is.False);
    }
}
