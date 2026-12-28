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
            Note(WGFileTextRef.Of(kind), WGFileNames.Part(kind), before.Texts.GetValueOrDefault(kind), after.Texts.GetValueOrDefault(kind));
        }

        foreach (var prompt in before.Answers.Keys.Union(after.Answers.Keys))
        {
            Note(WGFileTextRef.Of(prompt), WGFileNames.Prompt(prompt, proto), before.Answers.GetValueOrDefault(prompt), after.Answers.GetValueOrDefault(prompt));
        }

        foreach (var fact in WGPersonalFileRules.Facts)
        {
            Note(WGFileTextRef.Of(fact), WGFileNames.Fact(fact), Stated(before, fact), Stated(after, fact));
        }

        Note(default, Loc.GetString("wg-file-page-whohasit"), Sides(before, proto), Sides(after, proto));
        Note(default, Loc.GetString("wg-file-page-emergencycard"), Card(before, proto), Card(after, proto));
        return changes;

        void Note(WGFileTextRef text, string what, string? old, string? now)
        {
            if ((old ?? string.Empty) != (now ?? string.Empty))
                changes.Add(WGPersonalFileRules.IsPrivate(text, proto) ? $"{what}: changed, private" : $"{what}: \"{now}\"");
        }
    }

    private static string Stated(WGPersonalFileData file, WGFileFact fact)
    {
        var line = file.Stated(fact);
        return line.Statement == WGFactStatement.False ? $"{WGFileNames.Statement(line.Statement)}: {line.Words}" : WGFileNames.Statement(line.Statement);
    }

    private static string Card(WGPersonalFileData file, IPrototypeManager proto)
    {
        return string.Join(", ", file.CardFacts.Order().Select(WGFileNames.Fact)
            .Concat(file.CardPrompts.Select(prompt => WGFileNames.Prompt(prompt, proto)).Order(StringComparer.Ordinal)));
    }

    private static string Sides(WGPersonalFileData file, IPrototypeManager proto)
    {
        return string.Join(", ", file.Sides.Select(side => WGFileNames.Side(side, proto)).Order(StringComparer.Ordinal));
    }
}
