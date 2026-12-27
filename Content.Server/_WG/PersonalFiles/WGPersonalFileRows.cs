using System.Linq;
using System.Text.Json;
using Content.Server.Database;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

/// <summary>A character's file as the database has it.</summary>
public sealed class WGStoredPersonalFile
{
    public int ProfileId { get; set; }
    public int Slot { get; set; }

    /// <summary>The character's name.</summary>
    public string Name { get; set; } = "";

    /// <summary>What the player wrote, or null for a character who has neither a file nor been in a round.</summary>
    public WolfgatePersonalFile? File { get; set; }

    /// <summary>Whether staff stopped this player from writing files.</summary>
    public bool Locked { get; set; }

    /// <summary>Oldest first.</summary>
    public List<WolfgatePersonalFileEntry> Entries { get; set; } = new();
}

/// <summary>Turns a file into its row and back. What isn't free text is JSON by name, so old rows survive new facts and prompts.</summary>
public static class WGPersonalFileRows
{
    private sealed record Fact(string Statement, string Words);

    private sealed record Card(List<string> Facts, List<string> Prompts);

    public static WolfgatePersonalFile ToRow(int profile, WGPersonalFileData file)
    {
        return new WolfgatePersonalFile
        {
            ProfileId = profile,
            Personnel = file.Texts.GetValueOrDefault(WGFileKind.Personnel, ""),
            Medical = file.Texts.GetValueOrDefault(WGFileKind.Medical, ""),
            Security = file.Texts.GetValueOrDefault(WGFileKind.Security, ""),
            PrivateNotes = file.Texts.GetValueOrDefault(WGFileKind.Private, ""),
            Answers = JsonSerializer.Serialize(file.Answers.ToDictionary(answer => answer.Key.Id, answer => answer.Value)),
            Facts = JsonSerializer.Serialize(file.Facts.ToDictionary(fact => fact.Key.ToString(),
                fact => new Fact(fact.Value.Statement.ToString(), fact.Value.Words))),
            Sides = JsonSerializer.Serialize(file.Sides.Select(side => side.Id).ToList()),
            Card = JsonSerializer.Serialize(new Card(file.CardFacts.Select(fact => fact.ToString()).ToList(),
                file.CardPrompts.Select(prompt => prompt.Id).ToList())),
            FiledWith = "[]",
            UpdatedAt = DateTime.UtcNow,
        };
    }

    /// <summary>The sides a row says the character was filed with.</summary>
    public static List<ProtoId<WGFileSidePrototype>> FiledWith(WolfgatePersonalFile? row)
    {
        return (Read<List<string>>(row?.FiledWith ?? "") ?? new()).Select(side => new ProtoId<WGFileSidePrototype>(Side(side))).Distinct().ToList();
    }

    /// <summary>The column for the sides a character was filed with.</summary>
    public static string FiledWith(IEnumerable<ProtoId<WGFileSidePrototype>> sides)
    {
        return JsonSerializer.Serialize(sides.Select(side => side.Id).ToList());
    }

    /// <summary>The file in a row. A character without a row has an untouched one, and a part that can't be read is empty.</summary>
    public static WGPersonalFileData FromRow(WolfgatePersonalFile? row)
    {
        var file = new WGPersonalFileData();
        if (row == null)
            return file;

        AddText(file, WGFileKind.Personnel, row.Personnel);
        AddText(file, WGFileKind.Medical, row.Medical);
        AddText(file, WGFileKind.Security, row.Security);
        AddText(file, WGFileKind.Private, row.PrivateNotes);

        foreach (var (prompt, answer) in Read<Dictionary<string, string>>(row.Answers) ?? new())
        {
            file.Answers[Resolve(WGLegacyPrototypeIds.FilePrompts, prompt)] = answer;
        }

        foreach (var (name, stated) in Read<Dictionary<string, Fact>>(row.Facts) ?? new())
        {
            if (Enum.TryParse<WGFileFact>(name, out var fact) && Enum.TryParse<WGFactStatement>(stated.Statement, out var statement))
                file.Facts[fact] = new WGFactLine(statement, stated.Words);
        }

        foreach (var side in Read<List<string>>(row.Sides) ?? new())
        {
            file.Sides.Add(Side(side));
        }

        if (Read<Card>(row.Card) is not { } card)
            return file;

        file.CardFacts.Clear();
        foreach (var name in card.Facts ?? new())
        {
            if (Enum.TryParse<WGFileFact>(name, out var fact))
                file.CardFacts.Add(fact);
        }

        foreach (var prompt in card.Prompts ?? new())
        {
            file.CardPrompts.Add(Resolve(WGLegacyPrototypeIds.FilePrompts, prompt));
        }

        return file;
    }

    /// <summary>The current ID of a side that a row or an entry names.</summary>
    public static string Side(string side)
    {
        return Resolve(WGLegacyPrototypeIds.FileSides, side);
    }

    private static string Resolve(IReadOnlyDictionary<string, string> table, string id)
    {
        return WGLegacyPrototypeIds.Resolve(table, id);
    }

    private static void AddText(WGPersonalFileData file, WGFileKind kind, string text)
    {
        if (text.Length > 0)
            file.Texts[kind] = text;
    }

    private static T? Read<T>(string json) where T : class
    {
        try
        {
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
