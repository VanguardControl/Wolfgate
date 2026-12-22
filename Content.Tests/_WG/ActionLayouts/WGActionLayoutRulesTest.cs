#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.ActionLayouts;
using Content.Shared._WG.ActionLayouts;
using NUnit.Framework;

namespace Content.Tests._WG.ActionLayouts;

/// <summary>How saved orders and a body's actions fit together, and how rows are read. Letters stand for prototype IDs.</summary>
[TestFixture]
[TestOf(typeof(WGActionLayoutRules))]
public sealed class WGActionLayoutRulesTest
{
    private static List<string> Ids(string letters)
    {
        return letters.Select(c => c.ToString()).ToList();
    }

    private static string Text(IEnumerable<string> ids)
    {
        return string.Concat(ids);
    }

    /// <summary>The bar the client builds: the body's actions, given in the default order, sorted by rank.</summary>
    private static string Bar(string body, string saved)
    {
        var ranks = WGActionLayoutRules.Ranks(Ids(body), Ids(saved));
        return Text(Enumerable.Range(0, body.Length).OrderBy(i => ranks[i]).Select(i => body[i].ToString()));
    }

    [TestCase("ABCD", "", "ABCD", TestName = "No saved order keeps the default")]
    [TestCase("ABCD", "DBCA", "DBCA", TestName = "A full order is followed")]
    [TestCase("ABCD", "CA", "CABD", TestName = "Unknown actions go behind the known ones in the default order")]
    [TestCase("ABCD", "XDYYA", "DABC", TestName = "Saved actions the body lacks leave no hole")]
    [TestCase("LLA", "LAL", "LAL", TestName = "Copies of a prototype take their places in turn")]
    [TestCase("LLA", "AL", "ALL", TestName = "A copy more than saved is unknown")]
    [TestCase("LA", "LAL", "LA", TestName = "A copy fewer than saved leaves no hole")]
    public void BarFollowsSavedOrder(string body, string saved, string expected)
    {
        Assert.That(Bar(body, saved), Is.EqualTo(expected));
    }

    [Test]
    public void SecondCopyTakesTheSecondPlace()
    {
        Assert.That(WGActionLayoutRules.Ranks(Ids("LLAL"), Ids("LAL")),
            Is.EqualTo(new[] { 0, 2, 1, WGActionLayoutRules.Unknown }));
    }

    [Test]
    public void ActionWithoutPrototypeIsUnknown()
    {
        Assert.That(WGActionLayoutRules.Ranks(new[] { null, "A" }, Ids("A")), Is.EqualTo(new[] { WGActionLayoutRules.Unknown, 0 }));
    }

    [TestCase("", "BA", "AB", "BA", TestName = "The first order is the bar")]
    [TestCase("ABC", "CAB", "ABC", "CAB", TestName = "A full bar replaces the order")]
    [TestCase("XAYBZ", "BA", "AB", "XBZAY", TestName = "Actions the body lacks stay behind the one they followed")]
    [TestCase("AXYB", "AB", "AB", "AXYB", TestName = "Neighbouring lacking actions keep their order")]
    [TestCase("AXB", "ABN", "ABN", "AXBN", TestName = "New actions join where the bar has them")]
    [TestCase("ABC", "AC", "ABC", "AC", TestName = "An action taken off the bar is left out")]
    [TestCase("ABXC", "AC", "ABC", "AXC", TestName = "What followed an action taken off moves up")]
    [TestCase("LAL", "AL", "AL", "ALL", TestName = "A copy the body lacks is kept")]
    [TestCase("LAL", "AL", "ALL", "AL", TestName = "A copy taken off the bar is left out")]
    public void MergeKeepsWhatTheBodyLacks(string saved, string bar, string body, string expected)
    {
        Assert.That(Text(WGActionLayoutRules.Merge(Ids(saved), Ids(bar), Ids(body))), Is.EqualTo(expected));
    }

    /// <summary>Recording a bar nobody touched gives the saved order back, so nothing would be sent.</summary>
    [TestCase("XAYBZ", "ABN")]
    [TestCase("LALXA", "LAAL")]
    [TestCase("XY", "AB")]
    public void MergeOfUntouchedBarOnlyAddsNewActions(string saved, string body)
    {
        var merged = Text(WGActionLayoutRules.Merge(Ids(saved), Ids(Bar(body, saved)), Ids(body)));
        Assert.That(merged, Does.StartWith(saved));
        Assert.That(Bar(body, merged), Is.EqualTo(Bar(body, saved)), "The merged order must give the same bar.");
    }

    [Test]
    public void MergeStaysWithinTheLimit()
    {
        var saved = Enumerable.Range(0, WGActionLayoutRules.MaxActions).Select(i => $"Gone{i}").ToList();
        var bar = new List<string> { "A", "B" };
        var merged = WGActionLayoutRules.Merge(saved, bar, bar);
        Assert.Multiple(() =>
        {
            Assert.That(merged, Has.Count.EqualTo(WGActionLayoutRules.MaxActions));
            Assert.That(merged, Does.Contain("A").And.Contain("B"), "Actions on the bar win over ones the body lacks.");
            Assert.That(merged, Does.Contain("Gone0").And.Not.Contain($"Gone{WGActionLayoutRules.MaxActions - 1}"));
        });

        var wide = Enumerable.Range(0, WGActionLayoutRules.MaxActions + 5).Select(i => $"Here{i}").ToList();
        Assert.That(WGActionLayoutRules.Merge(saved, wide, wide), Has.Count.EqualTo(WGActionLayoutRules.MaxActions));
    }

    [Test]
    public void RowsAreReadSafely()
    {
        var rows = new List<WGStoredActionLayout>
        {
            new("OldKey", "[\"A\"]"),
            new("Key", "[\"B\",\"Gone\",null,\"OldAction\"]"),
            new("Renamed", "[\"A\",\"B\"]"),
            new("Retired", "[\"A\"]"),
            new("Broken", "[\"A\""),
            new("WrongShape", "{\"a\":1}"),
            new("Null", "null"),
            new("AllGone", "[\"Gone\"]"),
        };
        var keys = new HashSet<string> { "Key", "NewKey", "Broken", "WrongShape", "Null", "AllGone" };
        var actions = new HashSet<string> { "A", "B", "NewAction" };
        var read = WGActionLayoutStore.Read(rows,
            new Dictionary<string, string> { ["OldKey"] = "Key", ["Renamed"] = "NewKey" },
            new Dictionary<string, string> { ["OldAction"] = "NewAction" },
            keys.Contains,
            actions.Contains,
            out var unreadable);

        Assert.Multiple(() =>
        {
            Assert.That(read.Keys, Is.EquivalentTo(new[] { "Key", "NewKey" }));
            Assert.That(read["Key"], Is.EqualTo(new[] { "B", "NewAction" }), "The row under the current key wins; removed actions are dropped.");
            Assert.That(read["NewKey"], Is.EqualTo(new[] { "A", "B" }), "A renamed key keeps its order.");
            Assert.That(unreadable, Is.EquivalentTo(new[] { "Broken", "WrongShape", "Null" }));
        });
    }

    [Test]
    public void DataRoundTrips()
    {
        var order = new List<string> { "ActionXenoRest", "ActionXenoTailStab", "ActionXenoRest" };
        Assert.That(WGActionLayoutStore.Deserialize(WGActionLayoutStore.Serialize(order)), Is.EqualTo(order));
    }
}
