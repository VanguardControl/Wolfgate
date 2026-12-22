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

    /// <summary>Where a gained action goes. A dot is a button the order can't name; -1 means it has no saved place.</summary>
    [TestCase(".AB", "C", "ABC", 3, TestName = "Behind the last known button, past an unknown one in front")]
    [TestCase("ABU.", "C", "ABC", 2, TestName = "Before the unknown buttons at the end")]
    [TestCase(".AC", "B", "ABC", 2, TestName = "Before the first button saved later")]
    [TestCase(".BC", "A", "ABC", 1, TestName = "Before the first known button")]
    [TestCase(".U", "A", "A", 0, TestName = "In front when the bar has no known button")]
    [TestCase("", "A", "A", 0, TestName = "On an empty bar")]
    [TestCase("ABCA", "D", "ABCDA", 3, TestName = "Copies count by where they stand")]
    [TestCase("BCA", "A", "ABCA", 0, TestName = "A missing first copy goes back to the front")]
    [TestCase("ABC", "A", "ABCA", 3, TestName = "A missing second copy goes back to the end")]
    [TestCase("CAB", "D", "ABCD", 3, TestName = "A bar out of order still finds the end")]
    [TestCase("AB", "U", "ABC", -1, TestName = "An unsaved action has no place")]
    [TestCase("AB", "A", "AB", -1, TestName = "A copy more than saved has no place")]
    public void GainedActionFindsItsPlace(string bar, string id, string saved, int expected)
    {
        var buttons = bar.Select(c => c == '.' ? null : c.ToString()).ToList();
        var found = WGActionLayoutRules.TryGetInsertIndex(buttons, id, Ids(saved), out var index);
        Assert.That(found, Is.EqualTo(expected >= 0));
        Assert.That(index, Is.EqualTo(expected >= 0 ? expected : bar.Length));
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
            new("OldKey", "{\"order\":[\"A\"]}"),
            new("Key", "{\"order\":[\"B\",\"Gone\",null,\"OldAction\"]}"),
            new("Older", "{\"order\":[\"B\"]}"),
            new("Renamed", "{\"order\":[\"A\",\"B\"],\"laterField\":{\"x\":1}}"),
            new("Retired", "{\"order\":[\"A\"]}"),
            new("Broken", "{\"order\":[\"A\""),
            new("WrongShape", "[\"A\"]"),
            new("NoOrder", "{\"a\":1}"),
            new("Null", "null"),
            new("AllGone", "{\"order\":[\"Gone\"]}"),
        };
        var keys = new HashSet<string> { "Key", "NewKey", "Broken", "WrongShape", "NoOrder", "Null", "AllGone" };
        var actions = new HashSet<string> { "A", "B", "NewAction" };
        var read = WGActionLayoutStore.Read(rows,
            new Dictionary<string, string> { ["OldKey"] = "Key", ["Older"] = "Renamed", ["Renamed"] = "NewKey" },
            new Dictionary<string, string> { ["OldAction"] = "MiddleAction", ["MiddleAction"] = "NewAction", ["B"] = "A" },
            keys.Contains,
            actions.Contains,
            out var unreadable);

        Assert.Multiple(() =>
        {
            Assert.That(read.Keys, Is.EquivalentTo(new[] { "Key", "NewKey" }));
            Assert.That(read["Key"], Is.EqualTo(new[] { "B", "NewAction" }), "The row under the current key wins, renames are followed to the end, removed actions are dropped and existing ones never renamed.");
            Assert.That(read["NewKey"], Is.EqualTo(new[] { "A", "B" }), "Of two old names the newer wins, and a field from a later version is skipped.");
            Assert.That(unreadable, Is.EquivalentTo(new[] { "Broken", "WrongShape", "NoOrder", "Null" }));
        });
    }

    [Test]
    public void RenamesInACircleEnd()
    {
        var circle = new Dictionary<string, string> { ["A"] = "B", ["B"] = "A" };
        Assert.That(WGActionLayoutStore.Current("A", circle, _ => false).Id, Is.EqualTo("A").Or.EqualTo("B"));
        Assert.That(WGActionLayoutStore.Current("A", circle, id => id == "B"), Is.EqualTo(("B", 1)));
    }

    [Test]
    public void DataRoundTrips()
    {
        var order = new List<string> { "ActionXenoRest", "ActionXenoTailStab", "ActionXenoRest" };
        Assert.That(WGActionLayoutStore.Deserialize(WGActionLayoutStore.Serialize(order)), Is.EqualTo(order));
    }
}
