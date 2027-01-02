using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics;
using NUnit.Framework;

namespace Content.Tests._WG.Psionics;

/// <summary>Which power the psionic wheel puts in which cell, and how it finds the cell under the pointer.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicWheelLayout))]
public sealed class WGPsionicWheelLayoutTest
{
    private const string Hush = "Hush";
    private const string Stasis = "Stasis";

    private static WGPsionicWheelPower Core(string id) => new(id, WGPsionicPage.Core, null, null, 1);
    private static WGPsionicWheelPower Power(string id, string discipline, int depth) => new(id, WGPsionicPage.Power, discipline, null, depth);
    private static WGPsionicWheelPower Mode(string id, string parent) => new(id, WGPsionicPage.Power, null, parent, 1);
    private static WGPsionicWheelPower Under(string id) => new(id, WGPsionicPage.Undercurrent, null, null, 1);

    private static WGPsionicWheelCells Powers(params WGPsionicWheelPower[] powers)
    {
        return WGPsionicWheelLayout.Build(powers, WGPsionicWheelPage.Powers, Hush, Stasis);
    }

    [Test]
    public void PrimaryClimbsTheRightAndSecondaryTakesTheLeft()
    {
        var cells = Powers(
            Core(WGPsionics.BeStill),
            Core(WGPsionics.Overdraw),
            Power("Hush1", Hush, 1),
            Power("Hush2", Hush, 2),
            Power("Stasis1", Stasis, 1));

        Assert.That(cells.Centre, Is.EqualTo(WGPsionics.BeStill));
        Assert.That(cells.Inner[WGPsionicWheelLayout.Bottom], Is.EqualTo("Hush1"));
        Assert.That(cells.Inner[WGPsionicWheelLayout.LowerRight], Is.EqualTo("Hush2"));
        Assert.That(cells.Inner[WGPsionicWheelLayout.UpperLeft], Is.EqualTo("Stasis1"));
        Assert.That(cells.Inner[WGPsionicWheelLayout.UpperRight], Is.Null, "an unearned primary slot should stay empty.");
        Assert.That(cells.Inner[WGPsionicWheelLayout.Top], Is.Null);
        Assert.That(cells.Inner[WGPsionicWheelLayout.LowerLeft], Is.Null);
        Assert.That(cells.Outer, Does.Contain(WGPsionics.Overdraw), "core powers go on the outer ring.");
        Assert.That(cells.Hidden, Is.Empty);

        Assert.That(WGPsionicWheelLayout.SlotMeaning(WGPsionicWheelLayout.Top, out var primary, out var depth));
        Assert.That(primary && depth == 4, "the top inner cell is the primary capstone.");
        Assert.That(WGPsionicWheelLayout.SlotMeaning(WGPsionicWheelLayout.LowerLeft, out primary, out depth));
        Assert.That(!primary && depth == 2);
    }

    [Test]
    public void ModesSitBesideTheirParents()
    {
        var cells = Powers(
            Core(WGPsionics.BeStill),
            Core(WGPsionics.Overdraw),
            Mode("OverdrawMode", WGPsionics.Overdraw),
            Power("Hush1", Hush, 1),
            Mode("Hush1Mode", "Hush1"),
            Power("Stasis2", Stasis, 2),
            Mode("Stasis2Mode", "Stasis2"));

        AssertBeside(cells, "Hush1Mode", WGPsionicWheelRing.Inner, WGPsionicWheelLayout.Bottom);
        AssertBeside(cells, "Stasis2Mode", WGPsionicWheelRing.Inner, WGPsionicWheelLayout.LowerLeft);
        var overdraw = System.Array.IndexOf(cells.Outer, WGPsionics.Overdraw);
        AssertBeside(cells, "OverdrawMode", WGPsionicWheelRing.Outer, overdraw);
        Assert.That(cells.Inner, Has.No.Member("Hush1Mode"), "a mode never takes an inner cell.");
    }

    [Test]
    public void ExtrasAndTheRestOverflowOutward()
    {
        var powers = new List<WGPsionicWheelPower>
        {
            Core(WGPsionics.BeStill),
            Power("Hush1", Hush, 1),
            Power("Hush1Alternate", Hush, 1),
            Power("Other1", "Fold", 1),
            new("Lance", WGPsionicPage.Keystone, null, null, 1),
        };

        for (var i = 0; i < 12; i++)
        {
            powers.Add(Core($"Core{i}"));
        }

        var cells = WGPsionicWheelLayout.Build(powers, WGPsionicWheelPage.Powers, Hush, Stasis);
        Assert.That(cells.Inner[WGPsionicWheelLayout.Bottom], Is.EqualTo("Hush1"));
        Assert.That(cells.Outer.All(c => c != null), "the outer ring should be full.");
        Assert.That(cells.Inner[WGPsionicWheelLayout.UpperLeft], Is.Not.Null, "a full ring should spill into a free cell on the left.");
        Assert.That(cells.Inner[WGPsionicWheelLayout.LowerLeft], Is.Not.Null, "a full ring should spill into a free cell on the left.");
        Assert.That(cells.Outer.Count(c => c != null) + cells.Hidden.Count, Is.EqualTo(powers.Count - 4),
            "every power but the centre and the inner ones should have a cell or be counted hidden.");
        Assert.That(cells.Hidden, Has.Count.EqualTo(1));

        var placed = cells.Outer.Concat(cells.Inner).Append(cells.Centre).Where(c => c != null).ToList();
        Assert.That(placed, Is.Unique);
    }

    [Test]
    public void UndercurrentHasItsOwnPage()
    {
        var powers = new List<WGPsionicWheelPower> { Core(WGPsionics.BeStill), Power("Hush1", Hush, 1) };
        Assert.That(WGPsionicWheelLayout.HasUndercurrent(powers), Is.False);

        for (var i = 0; i < 8; i++)
        {
            powers.Add(Under($"Under{i}"));
        }

        powers.Add(Mode("Under0Mode", "Under0"));
        Assert.That(WGPsionicWheelLayout.HasUndercurrent(powers));

        var page = WGPsionicWheelLayout.Build(powers, WGPsionicWheelPage.Undercurrent, Hush, Stasis);
        Assert.That(page.Centre, Is.EqualTo("Under0"), "the first Undercurrent power is the centre.");
        Assert.That(page.Inner, Is.EqualTo(new[] { "Under1", "Under2", "Under3", "Under4", "Under5", "Under6" }));
        Assert.That(page.Outer, Does.Contain("Under7"));
        Assert.That(page.Outer, Does.Contain("Under0Mode"), "a mode follows its parent's page.");
        Assert.That(page.Outer, Has.No.Member(WGPsionics.BeStill));

        var main = WGPsionicWheelLayout.Build(powers, WGPsionicWheelPage.Powers, Hush, Stasis);
        Assert.That(main.Centre, Is.EqualTo(WGPsionics.BeStill));
        Assert.That(main.Outer.Concat(main.Inner).Where(c => c != null), Has.None.StartsWith("Under"));
    }

    [Test]
    public void EveryCellIsFoundUnderItsOwnCentre()
    {
        Check(WGPsionicWheelRing.Centre, 0);
        for (var i = 0; i < WGPsionicWheelLayout.InnerCells; i++)
        {
            Check(WGPsionicWheelRing.Inner, i);
        }

        for (var i = 0; i < WGPsionicWheelLayout.OuterCells; i++)
        {
            Check(WGPsionicWheelRing.Outer, i);
        }

        Assert.That(WGPsionicWheelLayout.TryCell((3, 0), out _, out _), Is.False);
        Assert.That(WGPsionicWheelLayout.Centre(WGPsionicWheelLayout.Axial(WGPsionicWheelRing.Inner, WGPsionicWheelLayout.Top)).Y,
            Is.LessThan(0f), "the top cell should be above the centre.");

        static void Check(WGPsionicWheelRing ring, int index)
        {
            var axial = WGPsionicWheelLayout.Axial(ring, index);
            var point = WGPsionicWheelLayout.Centre(axial) + new System.Numerics.Vector2(0.3f, -0.2f);
            Assert.That(WGPsionicWheelLayout.Pick(point), Is.EqualTo(axial));
            Assert.That(WGPsionicWheelLayout.TryCell(axial, out var foundRing, out var foundIndex));
            Assert.That((foundRing, foundIndex), Is.EqualTo((ring, index)));
        }
    }

    [Test]
    public void PayingDimsWhatCannotBeAfforded()
    {
        Assert.That(WGPsionicWheelLayout.Pay(0, false, 0, 0, false, 2, out _, out _), Is.EqualTo(WGPsionicWheelPay.Free));
        Assert.That(WGPsionicWheelLayout.Pay(2, false, 3, 0, false, 2, out _, out _), Is.EqualTo(WGPsionicWheelPay.Held));
        Assert.That(WGPsionicWheelLayout.Pay(2, false, 1, 0, false, 2, out _, out _), Is.EqualTo(WGPsionicWheelPay.Short));
        Assert.That(WGPsionicWheelLayout.Pay(2, false, 1, 0, true, 2, out _, out var borrowed), Is.EqualTo(WGPsionicWheelPay.Borrowed));
        Assert.That(borrowed, Is.EqualTo(1));
        Assert.That(WGPsionicWheelLayout.Pay(3, false, 0, 1, true, 2, out _, out _), Is.EqualTo(WGPsionicWheelPay.Short),
            "debt already owed counts against what overdraw can borrow.");
        Assert.That(WGPsionicWheelLayout.Pay(3, true, 5, 0, false, 2, out var total, out _), Is.EqualTo(WGPsionicWheelPay.Held));
        Assert.That(total, Is.EqualTo(5), "a power that spends everything takes every Hold carried.");
    }

    private static void AssertBeside(WGPsionicWheelCells cells, string mode, WGPsionicWheelRing ring, int index)
    {
        var at = System.Array.IndexOf(cells.Outer, mode);
        Assert.That(at, Is.GreaterThanOrEqualTo(0), $"{mode} has no outer cell.");
        Assert.That(WGPsionicWheelLayout.Beside(ring, index), Does.Contain(at), $"{mode} is not beside its parent.");
    }
}
