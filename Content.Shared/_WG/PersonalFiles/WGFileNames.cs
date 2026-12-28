using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>What the pieces of a file are called, for windows and for the admin log that staff read as a file's history.</summary>
public static class WGFileNames
{
    public static string Part(WGFileKind kind)
    {
        return Loc.GetString($"wg-file-page-{kind.ToString().ToLowerInvariant()}");
    }

    /// <summary>A fact's name, as its player sees it.</summary>
    public static string Fact(WGFileFact fact)
    {
        return Loc.GetString($"wg-file-fact-name-{fact.ToString().ToLowerInvariant()}");
    }

    public static string Statement(WGFactStatement statement)
    {
        return Loc.GetString($"wg-file-statement-{statement.ToString().ToLowerInvariant()}");
    }

    public static string Entry(WGFileEntryKind kind)
    {
        return Loc.GetString($"wg-file-entry-{kind.ToString().ToLowerInvariant()}");
    }

    /// <summary>A prompt's label, or its ID if there is no such prompt any more.</summary>
    public static string Prompt(ProtoId<WGFilePromptPrototype> id, IPrototypeManager proto)
    {
        return proto.TryIndex(id, out var prompt) ? Loc.GetString(prompt.Label) : id.Id;
    }

    /// <summary>A side's name, or its ID if there is no such side any more.</summary>
    public static string Side(ProtoId<WGFileSidePrototype> id, IPrototypeManager proto)
    {
        return proto.TryIndex(id, out var side) ? Loc.GetString(side.Name) : id.Id;
    }

    /// <summary>A character slot, counted from one as the panel does.</summary>
    public static string Slot(int slot)
    {
        return Loc.GetString("wg-file-slot", ("slot", slot + 1));
    }
}
