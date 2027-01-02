#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server._WG.Cathedral.News;
using NUnit.Framework;

namespace Content.Tests._WG.Cathedral;

/// <summary>What the Shard's people say, as it is written in the locale files.</summary>
[TestFixture]
public sealed class WGCathedralVoicesTest
{
    /// <summary>A bubble with more than this in it is gone before it is read.</summary>
    private const int Longest = 90;

    /// <summary>What is read when somebody is looked at, and isn't said.</summary>
    private static readonly string[] Looked = { "wg-cathedral-pilgrim-shut", "wg-cathedral-pilgrim-open", "wg-cathedral-stayed" };

    private static Dictionary<string, string> Read(string file)
    {
        var dir = TestContext.CurrentContext.TestDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "Resources")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.That(dir, Is.Not.Null, "No Resources folder above the tests.");
        var text = File.ReadAllText(Path.Combine(dir!, "Resources/Locale/en-US/_WG/Cathedral", file)).Replace("\r\n", "\n");
        return Regex.Matches(text, @"^(wg-cathedral-[\w-]+) = (.+)$", RegexOptions.Multiline).ToDictionary(line => line.Groups[1].Value, line => line.Groups[2].Value);
    }

    /// <summary>Twelve calls with an answer to each. No answer is good for another call, and one call has none.</summary>
    [Test]
    public void TwelvePairs()
    {
        var said = Read("voices.ftl");
        var calls = Enumerable.Range(1, 12).Select(call => said[$"wg-cathedral-call-{call}"]).ToArray();
        var answers = Enumerable.Range(1, 12).Select(call => said[$"wg-cathedral-answer-{call}"]).ToArray();
        Assert.That(calls.Concat(answers).Select(WGCathedralNewsSystem.Said), Is.Unique);
        Assert.That(calls, Has.All.EndsWith("?"));
        foreach (var answer in answers)
        {
            Assert.That(answers.Count(other => WGCathedralNewsSystem.Says(answer, other)), Is.EqualTo(1), answer);
            Assert.That(calls.Any(call => WGCathedralNewsSystem.Says(call, answer)), Is.False, $"Asking it says \"{answer}\".");
        }

        Assert.That(said.Keys, Has.Member("wg-cathedral-call-13").And.No.Member("wg-cathedral-answer-13"));
    }

    /// <summary>Nobody makes a speech.</summary>
    [Test]
    public void NobodyGoesOn([Values("voices.ftl", "news.ftl")] string file)
    {
        var said = Read(file);
        Assert.That(said, Is.Not.Empty);
        Assert.That(said.Where(line => line.Value.Length > Longest && !Looked.Contains(line.Key)).Select(line => line.Key), Is.Empty);
    }
}
