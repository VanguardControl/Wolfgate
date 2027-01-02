using System.Collections.Generic;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests._WG.Psionics;

/// <summary>How training is written down and what Coherency is worth.</summary>
[TestFixture, TestOf(typeof(WGPsionicPractice)), TestOf(typeof(WGCoherency))]
public sealed class WGPsionicGrowthTest
{
    [Test]
    public void TrainingIsReadBackAsItWasWritten()
    {
        var practice = new Dictionary<ProtoId<WGPsionicPowerPrototype>, int> { ["B"] = 3, ["A"] = 1, ["Done"] = 0 };
        var text = WGPsionicPractice.Write(practice);
        Assert.That(text, Is.EqualTo("A=1,B=3"));
        Assert.That(WGPsionicPractice.Read(text), Is.EquivalentTo(new Dictionary<ProtoId<WGPsionicPowerPrototype>, int> { ["A"] = 1, ["B"] = 3 }));
    }

    [TestCase(null, 0)]
    [TestCase("", 0)]
    [TestCase("A", 0)]
    [TestCase("A=x,=2,B=-1,C=0", 0)]
    [TestCase("A=1, B=2,,", 2)]
    public void NonsenseCountsAsTrained(string text, int count)
    {
        Assert.That(WGPsionicPractice.Read(text), Has.Count.EqualTo(count));
    }

    [TestCase(0f, 0, 1f)]
    [TestCase(24.9f, 0, 1.0498f)]
    [TestCase(25f, 1, 1.05f)]
    [TestCase(50f, 2, 1.1f)]
    [TestCase(100f, 4, 1.2f)]
    [TestCase(5000f, 4, 1.2f)]
    [TestCase(-5f, 0, 1f)]
    [TestCase(float.NaN, 0, 1f)]
    public void NobodyGetsMoreThanTheWholeBonus(float strength, int step, float factor)
    {
        Assert.That(WGCoherency.Step(strength), Is.EqualTo(step));
        Assert.That(WGCoherency.Factor(strength, 0.2f), Is.EqualTo(factor).Within(0.0001f));
    }

    [Test]
    public void APairIsTheSameEitherWayRound()
    {
        Assert.That(WGCoherency.Pair(7, 3), Is.EqualTo(WGCoherency.Pair(3, 7)));
    }
}
