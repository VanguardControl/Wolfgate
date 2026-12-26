#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Content.Shared._WG.BalanceClasses;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>One row of results on its way into the files.</summary>
public sealed class WGBalanceRow
{
    public required WGBalanceSubject Subject;
    public Dictionary<ProtoId<WGBalanceSituationPrototype>, float> Seconds = new();
    public float Strength;
    public int Class;
    public ProtoId<WGBalanceSituationPrototype>? BestAt;
    public EntProtoId? OutclassedBy;
    public WGBalanceByHand ByHand;

    /// <summary>Whether this run measured it, rather than taking it over from the last.</summary>
    public bool Measured;

    /// <summary>What went wrong, for the person who reads the run.</summary>
    public string? Fault;
}

/// <summary>Grades rows and writes them as prototypes and as a table for people.</summary>
public static class WGBalanceReport
{
    /// <summary>Works out strength, class and who is outclassed from the seconds.</summary>
    /// <param name="rows">Every row, of any group.</param>
    /// <param name="previous">The class each item had in the last results.</param>
    public static void Grade(List<WGBalanceRow> rows, IReadOnlyDictionary<string, int> previous)
    {
        foreach (var row in rows)
        {
            if (row.ByHand != WGBalanceByHand.None)
                continue;
            var group = row.Subject.Group;
            (row.Strength, row.BestAt) = WGBalanceMath.Strength(group, row.Seconds);
            row.Strength = MathF.Round(row.Strength, 2);
            row.Class = WGBalanceMath.Class(group, row.Strength,
                previous.TryGetValue(row.Subject.First.Id, out var old) ? old : null);
        }

        foreach (var row in rows)
        {
            row.OutclassedBy = null;
            if (row.ByHand != WGBalanceByHand.None || row.Class == WGBalanceMath.NotAWeapon)
                continue;
            row.OutclassedBy = rows
                .Where(o => o.Subject.Group == row.Subject.Group && o.Class == row.Class && o.ByHand == WGBalanceByHand.None &&
                            WGBalanceMath.Outclassed(row.Subject.Group, row.Seconds, o.Seconds))
                .OrderByDescending(o => o.Strength).ThenBy(o => o.Subject.First.Id, StringComparer.Ordinal)
                .FirstOrDefault()?.Subject.First;
        }
    }

    /// <summary>The results as YAML.</summary>
    public static string Yaml(IEnumerable<WGBalanceRow> rows)
    {
        var text = new StringBuilder("# Written by WGBalanceArenaTest. Don't edit it by hand: run the arena, as the module's README says.\n");
        foreach (var row in Sorted(rows))
        {
            text.Append('\n');
            text.Append("- type: wgBalanceResult\n");
            text.Append($"  id: {row.Subject.RowId}\n");
            text.Append($"  group: {row.Subject.Group.ID}\n");
            text.Append($"  items: [ {string.Join(", ", row.Subject.Items.Select(i => i.Id))} ]\n");
            text.Append($"  hash: \"{row.Subject.Hash}\"\n");
            if (row.ByHand != WGBalanceByHand.None)
            {
                text.Append($"  byHand: {row.ByHand}\n");
                continue;
            }

            text.Append("  seconds:\n");
            foreach (var situation in row.Subject.Group.Situations.Keys)
            {
                if (row.Seconds.TryGetValue(situation, out var seconds))
                    text.Append($"    {situation.Id}: {Number(seconds)}\n");
            }

            text.Append($"  strength: {Number(row.Strength, "0.00")}\n");
            text.Append($"  class: {row.Class}\n");
            if (row.BestAt is { } best)
                text.Append($"  bestAt: {best.Id}\n");
            if (row.OutclassedBy is { } better)
                text.Append($"  outclassedBy: {better.Id}\n");
        }

        return text.ToString();
    }

    /// <summary>The results as a table, one line per item. A time in brackets was worked out: the target never fell.</summary>
    public static string Csv(IEnumerable<WGBalanceRow> rows, IPrototypeManager prototypes, ILocalizationManager loc)
    {
        var situations = prototypes.EnumeratePrototypes<WGBalanceSituationPrototype>().OrderBy(s => s.ID, StringComparer.Ordinal).ToList();
        var text = new StringBuilder("Group,Name,ID,Class,Strength,Best At,Outclassed By,By Hand");
        foreach (var situation in situations)
        {
            text.Append(',').Append(Cell(loc.GetString(situation.Name) + " (s)"));
        }

        text.Append('\n');
        foreach (var row in Sorted(rows))
        {
            foreach (var item in row.Subject.Items)
            {
                var graded = row.ByHand == WGBalanceByHand.None;
                text.Append(Cell(loc.GetString(row.Subject.Group.Name))).Append(',')
                    .Append(Cell(prototypes.Index(item).Name)).Append(',')
                    .Append(item.Id).Append(',')
                    .Append(!graded ? "By Hand" : row.Class == WGBalanceMath.NotAWeapon ? "Not a Weapon" : row.Class.ToString()).Append(',')
                    .Append(graded ? Number(row.Strength, "0.00") : "").Append(',')
                    .Append(row.BestAt is { } best && row.Class > 0 ? Cell(loc.GetString(prototypes.Index(best).Name)) : "").Append(',')
                    .Append(row.OutclassedBy?.Id).Append(',')
                    .Append(graded ? "" : row.ByHand.ToString());
                foreach (var situation in situations)
                {
                    text.Append(',');
                    if (row.Seconds.TryGetValue(situation.ID, out var seconds))
                        text.Append(seconds > situation.TimeLimit + 1f ? $"({Number(seconds)})" : Number(seconds));
                }

                text.Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>The strongest and weakest of a group and how the classes filled, for the console.</summary>
    public static string Summary(WGBalanceGroupPrototype group, List<WGBalanceRow> rows, int count = 20)
    {
        var graded = rows.Where(r => r.Subject.Group == group && r.ByHand == WGBalanceByHand.None).OrderByDescending(r => r.Strength).ToList();
        var weapons = graded.Where(r => r.Class > 0).ToList();
        var text = new StringBuilder($"\n{group.ID}: {graded.Count} measured rows, {weapons.Count} weapons, ")
            .AppendLine($"{rows.Count(r => r.Subject.Group == group && r.ByHand != WGBalanceByHand.None)} by hand");
        text.AppendLine("  classes: " + string.Join(", ", Enumerable.Range(0, group.Bands.Count + 2).Select(c => $"{c}: {graded.Count(r => r.Class == c)}")));
        foreach (var situation in group.Situations.Keys)
        {
            var times = weapons.Where(r => r.Seconds.ContainsKey(situation)).Select(r => r.Seconds[situation]).Order().ToList();
            if (times.Count > 0)
                text.AppendLine($"  {situation}: fastest {times[0]:0.0}, median {times[times.Count / 2]:0.0}, slowest {times[^1]:0.0}, reference {group.Situations[situation]:0.0}");
        }

        foreach (var row in weapons.Take(count))
        {
            text.AppendLine(Line(row));
        }

        text.AppendLine("  ...");
        foreach (var row in weapons.Skip(Math.Max(count, weapons.Count - count)))
        {
            text.AppendLine(Line(row));
        }

        return text.ToString();
    }

    public static string Line(WGBalanceRow row)
    {
        var seconds = string.Join(" ", row.Seconds.Select(s => $"{s.Key.Id.Replace("WGBalance", "")}={Number(s.Value)}"));
        return row.ByHand != WGBalanceByHand.None
            ? $"  {row.Subject.First}: {row.ByHand} {row.Fault}"
            : $"  {row.Strength:0.00} class {row.Class} {row.Subject.First} (x{row.Subject.Items.Count}) {seconds}";
    }

    private static IEnumerable<WGBalanceRow> Sorted(IEnumerable<WGBalanceRow> rows)
    {
        return rows.OrderBy(r => r.Subject.Group.ID, StringComparer.Ordinal).ThenBy(r => r.Subject.First.Id, StringComparer.Ordinal);
    }

    private static string Number(float value, string format = "0.0") => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Cell(string text) => text.IndexOfAny([',', '"', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
}
