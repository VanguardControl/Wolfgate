#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.BalanceClasses;
using Robust.Shared;
using Robust.Shared.Log;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>
/// Not a check: measures how fast every weapon brings its targets down and writes the results. Run by hand, see the
/// README of <c>BalanceClasses</c>.
/// </summary>
[TestFixture, Explicit, NonParallelizable]
public sealed class WGBalanceArenaTest
{
    /// <summary>Set to <c>write</c> to write the results; anything else only prints them.</summary>
    private const string WriteVariable = "WG_BALANCE";

    /// <summary>Item IDs, comma-separated, to measure only those, changed or not.</summary>
    private const string ItemsVariable = "WG_BALANCE_ITEMS";

    /// <summary>Set to <c>1</c> to measure everything again.</summary>
    private const string AllVariable = "WG_BALANCE_ALL";

    private const string Folder = "Resources/Prototypes/_WG/BalanceClasses";
    private const int Lanes = 100;

    [Test]
    public async Task Measure()
    {
        var watch = Stopwatch.StartNew();
        var items = (Environment.GetEnvironmentVariable(ItemsVariable) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var all = Environment.GetEnvironmentVariable(AllVariable) == "1";

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        // Some joke items log errors when used. That is their fault and must not end a run.
        server.CfgMan.SetCVar(RTCVars.FailureLogLevel, LogLevel.Fatal);

        var subjects = new List<WGBalanceSubject>();
        var groups = new List<WGBalanceGroupPrototype>();
        var known = new Dictionary<string, WGBalanceResultPrototype>();
        var previous = new Dictionary<string, int>();
        var catalogue = new WGBalanceCatalogue(pair);
        await server.WaitPost(() =>
        {
            foreach (var result in server.ProtoMan.EnumeratePrototypes<WGBalanceResultPrototype>())
            {
                known[result.Hash] = result;
                foreach (var item in result.Items)
                {
                    if (result.ByHand == WGBalanceByHand.None)
                        previous[item] = result.Class;
                }
            }

            groups.AddRange(server.ProtoMan.EnumeratePrototypes<WGBalanceGroupPrototype>().OrderBy(g => g.ID, StringComparer.Ordinal));
            groups.ForEach(g => subjects.AddRange(catalogue.Subjects(g)));
        });

        var missing = items.Where(i => !subjects.Any(s => s.Items.Any(o => o.Id == i))).ToList();
        Assert.That(missing, Is.Empty, "no group holds these");

        var rows = new List<WGBalanceRow>();
        var wanted = new List<WGBalanceSubject>();
        foreach (var subject in subjects)
        {
            var asked = items.Count > 0 && subject.Items.Any(i => items.Contains(i.Id));
            if (asked || items.Count == 0 && (all || !known.ContainsKey(subject.Hash)))
                wanted.Add(subject);
            else if (known.TryGetValue(subject.Hash, out var old))
                rows.Add(new WGBalanceRow { Subject = subject, Seconds = new(old.Seconds), ByHand = old.ByHand });
        }

        var measured = await Measure(pair, wanted, Math.Min(Lanes, Math.Max(wanted.Count * 5, 10)));
        rows.AddRange(measured);
        WGBalanceReport.Grade(rows, previous);

        foreach (var group in groups)
        {
            TestContext.Out.WriteLine(items.Count > 0
                ? string.Join("\n", measured.Where(r => r.Subject.Group == group).Select(WGBalanceReport.Line))
                : WGBalanceReport.Summary(group, rows));
        }

        foreach (var row in measured.Where(r => r.Fault != null))
        {
            TestContext.Out.WriteLine($"FAULT {row.Subject.First}: {row.Fault}");
        }

        if (items.Count == 0 && catalogue.Unknown.Count > 0)
        {
            TestContext.Out.WriteLine("Not looked at, add each to the group's relevant or ignored list: " +
                                      string.Join(", ", catalogue.Unknown.Select(u => $"{u.Key} ({u.Value})")));
        }

        TestContext.Out.WriteLine($"{measured.Count} of {subjects.Count} rows measured in {watch.Elapsed.TotalSeconds:0} s");
        if (Environment.GetEnvironmentVariable(WriteVariable) == "write")
        {
            var folder = Path.Combine(RepoRoot(), Folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "results.yml"), WGBalanceReport.Yaml(rows));
            await File.WriteAllTextAsync(Path.Combine(folder, "results.csv"),
                WGBalanceReport.Csv(rows, server.ProtoMan, server.ResolveDependency<ILocalizationManager>()));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Measures each subject in every situation of its group. Each way to use a weapon is tried once, and the quickest
    /// is then fought five times; the median counts.
    /// </summary>
    public static async Task<List<WGBalanceRow>> Measure(TestPair pair, IReadOnlyList<WGBalanceSubject> subjects, int lanes, int repeats = 5)
    {
        var rows = subjects.Select(s => new WGBalanceRow { Subject = s, ByHand = s.ByHand, Measured = true }).ToList();
        var arena = new WGBalanceArena(pair);
        await arena.Build(lanes);

        var tries = new List<WGBalanceFight>();
        await pair.Server.WaitPost(() =>
        {
            foreach (var row in rows.Where(r => r.ByHand == WGBalanceByHand.None))
            {
                var styles = arena.Styles(row.Subject);
                foreach (var situation in row.Subject.Group.Situations.Keys)
                {
                    foreach (var style in styles)
                    {
                        tries.Add(new WGBalanceFight
                        {
                            Subject = row.Subject,
                            Situation = pair.Server.ProtoMan.Index(situation),
                            Style = style,
                        });
                    }
                }
            }
        });
        await arena.Run(tries);

        var fights = new List<WGBalanceFight>();
        foreach (var row in rows.Where(r => r.ByHand == WGBalanceByHand.None))
        {
            var mine = tries.Where(f => f.Subject == row.Subject).ToList();
            // One way that doesn't work leaves the others; a situation where none does leaves nothing to grade.
            if (mine.GroupBy(f => f.Situation).FirstOrDefault(g => g.All(f => f.Fault != null)) is { } broken)
            {
                row.Fault = $"{broken.Key.ID}: {broken.First().Fault}";
                row.ByHand = broken.All(f => f.Fault == WGBalanceArena.NoAmmunition)
                    ? WGBalanceByHand.NoAmmunition
                    : WGBalanceByHand.WouldNotWork;
                continue;
            }

            var quickest = mine.Where(f => f.Fault == null).GroupBy(f => f.Situation).Select(g => g.MinBy(f => f.Seconds)!).ToList();
            foreach (var best in quickest)
            {
                row.Seconds[best.Situation.ID] = MathF.Round(best.Seconds, 1);
            }

            // What is nowhere near a weapon after one look needs no five more.
            if (WGBalanceMath.Strength(row.Subject.Group, row.Seconds).Strength < row.Subject.Group.Floor * 0.6f)
                continue;

            foreach (var best in quickest)
            {
                for (var i = 1; i <= repeats; i++)
                {
                    fights.Add(new WGBalanceFight { Subject = row.Subject, Situation = best.Situation, Style = best.Style, Repeat = i });
                }
            }
        }

        await arena.Run(fights);
        foreach (var fought in fights.GroupBy(f => (f.Subject, f.Situation)))
        {
            var row = rows.First(r => r.Subject == fought.Key.Subject);
            var times = fought.Where(f => f.Fault == null).Select(f => f.Seconds).Order().ToList();
            if (times.Count > 0)
                row.Seconds[fought.Key.Situation.ID] = MathF.Round(times[times.Count / 2], 1);
            else
                row.Fault = fought.First().Fault;
        }

        return rows;
    }

    /// <summary>The folder the repository is in, found upward from the test's own.</summary>
    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); folder != null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, Folder)))
                return folder.FullName;
        }

        throw new DirectoryNotFoundException(Folder);
    }
}
