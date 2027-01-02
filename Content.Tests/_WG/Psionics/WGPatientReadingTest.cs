using System.Linq;
using Content.Shared._WG.Psionics.Lab;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>The patient monitor's seven coarse values: vague enough to be a guess, and never a tell.</summary>
[TestFixture]
[TestOf(typeof(WGPatientReading))]
public sealed class WGPatientReadingTest
{
    private static readonly float[][] Strays =
    {
        new float[] { 0, 0, 0, 0, 0, 0, 0 },
        new float[] { 1, 1, 1, 1, 1, 1, 1 },
        new float[] { -1, -1, -1, -1, -1, -1, -1 },
        new float[] { -1, 1, -1, 1, -1, 1, -1 },
        new float[] { 1, -1, 1, -1, 1, -1, 1 },
    };

    private static byte[] Flat => Enumerable.Repeat(WGPatientReading.Flat, WGPatientReading.Axes).ToArray();

    [Test]
    public void NobodyInParticularIsAlwaysFlat()
    {
        foreach (var stray in Strays)
        {
            Assert.That(WGPatientReading.Shape(null, 0, null, 0, 1f, stray), Is.EqualTo(Flat));
            Assert.That(WGPatientReading.Shape(2, 0, null, 0, 1f, stray), Is.EqualTo(Flat), "A latent gave themselves away.");
            Assert.That(WGPatientReading.Shape(2, 4, 5, 2, 0f, stray), Is.EqualTo(Flat));
        }
    }

    [Test]
    public void ALeanStandsOutAndSpills()
    {
        for (var axis = 0; axis < WGPatientReading.Axes; axis++)
        {
            foreach (var stray in Strays)
            {
                var deep = WGPatientReading.Shape(axis, 4, null, 0, 1f, stray);
                Assert.That(deep[axis], Is.EqualTo(WGPatientReading.Top));
                Assert.That(deep[(axis + 1) % WGPatientReading.Axes], Is.InRange(2, 3), "Its neighbours should lean with it.");
                Assert.That(deep[(axis + WGPatientReading.Axes - 1) % WGPatientReading.Axes], Is.InRange(2, 3), "Its neighbours should lean with it.");
                Assert.That(deep[(axis + 3) % WGPatientReading.Axes], Is.EqualTo(WGPatientReading.Flat));
            }
        }

        var both = WGPatientReading.Shape(0, 3, 3, 2, 1f, Strays[0]);
        Assert.That(both, Is.EqualTo(new byte[] { 3, 2, 2, 3, 2, 1, 2 }));
    }

    [Test]
    public void AShallowOrTiredMindCanReadAsAnybody()
    {
        Assert.That(WGPatientReading.Shape(2, 1, null, 0, 0.7f, Strays[2]), Is.EqualTo(Flat));
        Assert.That(WGPatientReading.Shape(2, 1, null, 0, 0.4f, Strays[2]), Is.EqualTo(Flat));
        foreach (var stray in Strays)
            Assert.That(WGPatientReading.Shape(2, 4, null, 0, 0.4f, stray).Max(), Is.LessThanOrEqualTo(3), "Burnout should thin it.");
    }
}
