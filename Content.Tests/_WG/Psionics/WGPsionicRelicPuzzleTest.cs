using Content.Shared._WG.Psionics.Progression;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>The relic's honeycomb: its size, what a touch turns, and that what it hands over can always be set right.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicRelicPuzzle))]
public sealed class WGPsionicRelicPuzzleTest
{
    [TestCase(0, 1)]
    [TestCase(1, 7)]
    [TestCase(2, 19)]
    [TestCase(3, 37)]
    public void AHoneycombHasItsRings(int radius, int cells)
    {
        Assert.That(WGPsionicRelicPuzzle.Count(radius), Is.EqualTo(cells));
        Assert.That(WGPsionicRelicPuzzle.Cells(radius), Has.Count.EqualTo(cells));
        Assert.That(WGPsionicRelicPuzzle.Cells(radius), Is.Unique);
    }

    [Test]
    public void ATouchTurnsACellAndThoseBesideIt()
    {
        var cells = WGPsionicRelicPuzzle.Cells(1);
        var centre = cells.IndexOf(default);
        Assert.That(WGPsionicRelicPuzzle.Press(0UL, centre, 1), Is.EqualTo(0b1111111UL), "the centre should turn all seven.");

        // A cell on the rim has the centre and two rim cells beside it.
        var rim = centre == 0 ? 1 : 0;
        var turned = WGPsionicRelicPuzzle.Press(0UL, rim, 1);
        Assert.That(System.Numerics.BitOperations.PopCount(turned), Is.EqualTo(4));
        Assert.That(WGPsionicRelicPuzzle.Hums(turned, centre));
        Assert.That(WGPsionicRelicPuzzle.Press(turned, rim, 1), Is.EqualTo(0UL), "touching a cell twice should undo it.");

        Assert.That(WGPsionicRelicPuzzle.Press(5UL, -1, 1), Is.EqualTo(5UL));
        Assert.That(WGPsionicRelicPuzzle.Press(5UL, 7, 1), Is.EqualTo(5UL));
    }

    [Test]
    public void WhatTheRelicHandsOverCanAlwaysBeSetRight()
    {
        var random = new System.Random(7);
        for (var round = 0; round < 40; round++)
        {
            var humming = WGPsionicRelicPuzzle.Scramble(1, 1 + round % 7, random);
            Assert.That(humming, Is.Not.EqualTo(0UL), "the relic was handed over already silent.");

            // Seven cells: try every set of touches.
            var solved = false;
            for (var touches = 0; touches < 1 << 7 && !solved; touches++)
            {
                var state = humming;
                for (var cell = 0; cell < 7; cell++)
                {
                    if ((touches & (1 << cell)) != 0)
                        state = WGPsionicRelicPuzzle.Press(state, cell, 1);
                }

                solved = state == 0UL;
            }

            Assert.That(solved, "the relic handed over something that can't be made silent.");
        }

        for (var round = 0; round < 20; round++)
        {
            var wide = WGPsionicRelicPuzzle.Scramble(2, 6 + round % 5, random);
            Assert.That(wide, Is.Not.EqualTo(0UL));
            Assert.That(wide >> 19, Is.EqualTo(0UL), "a cell outside the honeycomb hums.");
        }
    }
}
