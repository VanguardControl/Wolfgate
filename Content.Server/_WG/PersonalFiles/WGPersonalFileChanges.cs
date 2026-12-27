using System.Linq;
using Content.Shared._WG.PersonalFiles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

/// <summary>What the admin log says about texts in a file. The Private part is never quoted, only that it changed.</summary>
public static class WGPersonalFileChanges
{
    /// <summary>A line for each text that differs, with what it says now.</summary>
    public static List<string> Describe(WGPersonalFileData before, WGPersonalFileData after, IPrototypeManager proto)
    {
        var changes = new List<string>();
        foreach (var kind in WGPersonalFileRules.Kinds)
        {
            Note(WGFileTextRef.Of(kind), kind.ToString(), before.Texts.GetValueOrDefault(kind), after.Texts.GetValueOrDefault(kind));
        }

        foreach (var prompt in before.Answers.Keys.Union(after.Answers.Keys))
        {
            Note(WGFileTextRef.Of(prompt), prompt.Id, before.Answers.GetValueOrDefault(prompt), after.Answers.GetValueOrDefault(prompt));
        }

        foreach (var fact in WGPersonalFileRules.Facts)
        {
            Note(WGFileTextRef.Of(fact), fact.ToString(), Stated(before, fact), Stated(after, fact));
        }

        Note(default, "Sides", Sides(before), Sides(after));
        Note(default, "Emergency card", Card(before), Card(after));
        return changes;

        void Note(WGFileTextRef text, string what, string? old, string? now)
        {
            if ((old ?? string.Empty) != (now ?? string.Empty))
                changes.Add(WGPersonalFileRules.IsPrivate(text, proto) ? $"{what}: changed, private" : $"{what}: \"{now}\"");
        }
    }

    private static string Stated(WGPersonalFileData file, WGFileFact fact)
    {
        return file.Facts.TryGetValue(fact, out var line) ? $"{line.Statement} {line.Words}" : string.Empty;
    }

    private static string Card(WGPersonalFileData file)
    {
        return string.Join(", ", file.CardFacts.Order().Select(fact => fact.ToString())
            .Concat(file.CardPrompts.Select(prompt => prompt.Id).Order(StringComparer.Ordinal)));
    }

    private static string Sides(WGPersonalFileData file)
    {
        return string.Join(", ", file.Sides.Select(side => side.Id).Order(StringComparer.Ordinal));
    }
}
