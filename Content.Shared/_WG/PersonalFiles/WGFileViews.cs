using System.Linq;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>Whose file it is: what is known of a character apart from what their player wrote.</summary>
public sealed class WGFileSubject
{
    public WGPublicEntry Public = new(0, string.Empty, string.Empty, string.Empty, new());

    /// <summary>What is true of them, whatever the file says. A fact there is nothing to say about is left out.</summary>
    public Dictionary<WGFileFact, string> Truths = new();

    /// <summary>The languages they speak, which stand in the file until the player writes something else.</summary>
    public string Languages = string.Empty;

    /// <summary>
    /// The subject of a character's file. <paramref name="filedWith"/> are the sides that hold it, and <paramref name="title"/> is
    /// what the character is known to do.
    /// </summary>
    public static WGFileSubject Of(HumanoidCharacterProfile profile,
        int number,
        string name,
        string title,
        List<ProtoId<WGFileSidePrototype>> filedWith,
        string languages,
        IPrototypeManager proto)
    {
        var species = profile.CustomSpeciesName;
        if (string.IsNullOrWhiteSpace(species) && proto.TryIndex<SpeciesPrototype>(profile.Species, out var known))
            species = Loc.GetString(known.Name);

        return new WGFileSubject
        {
            Public = new WGPublicEntry(number, name, title, species, filedWith),
            Truths = WGPersonalFileFacts.Truths(profile, proto),
            Languages = languages,
        };
    }

    /// <summary>
    /// The sides that hold a character's file, in order: the one they are filed with now, those their player added and those they
    /// were filed with before. A side keeps its copy when somebody leaves it.
    /// </summary>
    public static List<ProtoId<WGFileSidePrototype>> Holders(ProtoId<WGFileSidePrototype>? home,
        IReadOnlyCollection<ProtoId<WGFileSidePrototype>> added,
        IReadOnlyCollection<ProtoId<WGFileSidePrototype>> old,
        IPrototypeManager proto)
    {
        var holders = new List<ProtoId<WGFileSidePrototype>>();
        foreach (var side in WGFileSidePrototype.All(proto))
        {
            var id = new ProtoId<WGFileSidePrototype>(side.ID);
            if (home == id || added.Contains(id) || old.Contains(id))
                holders.Add(id);
        }

        return holders;
    }
}

/// <summary>
/// Builds what a reader gets out of a file. The server sends it, and the creator's preview builds the same with the same code.
/// </summary>
public static class WGFileViews
{
    /// <summary>
    /// A part of a file for somebody who may read it. <paramref name="written"/> is null at a side that only holds entries of its
    /// own. Whoever reads the charges only gets nothing else.
    /// </summary>
    public static WGFileView Build(WGFileSubject subject,
        WGPersonalFileData? written,
        WGFileKind kind,
        ProtoId<WGFileSidePrototype> side,
        WGFileReading reading,
        List<WGFileEntryView> entries,
        IPrototypeManager proto)
    {
        var view = new WGFileView(subject.Public, kind, side, Number(subject.Public.Name, side, proto), new(), string.Empty, new(), new());
        if (kind == WGFileKind.Private || reading == WGFileReading.No)
            return view;

        if (reading == WGFileReading.ChargesOnly)
            return view with { Entries = entries.Where(entry => entry.Kind == WGFileEntryKind.Charge).ToList() };

        if (written == null)
            return view with { Entries = entries };

        return view with
        {
            Answers = Answers(subject, written, proto, prompt => prompt.File == kind),
            Text = written.Texts.GetValueOrDefault(kind, string.Empty),
            Facts = kind == WGFileKind.Medical ? WGPersonalFileFacts.Lines(written, subject.Truths) : new(),
            Entries = entries,
        };
    }

    /// <summary>What the emergency card shows: the facts and answers that are ticked, as the file states them.</summary>
    public static WGFileCard Card(WGFileSubject subject, WGPersonalFileData written, IPrototypeManager proto)
    {
        return new WGFileCard(subject.Public,
            WGPersonalFileFacts.CardLines(written, subject.Truths),
            Answers(subject, written, proto, prompt => prompt.Card && prompt.File != WGFileKind.Private && written.CardPrompts.Contains(prompt.ID)));
    }

    /// <summary>The answer to a prompt: the player's, else the character's languages where the prompt is about them.</summary>
    public static string Answer(WGFileSubject subject, WGPersonalFileData written, WGFilePromptPrototype prompt)
    {
        return written.Answers.TryGetValue(prompt.ID, out var answer) ? answer : prompt.Languages ? subject.Languages : string.Empty;
    }

    /// <summary>
    /// The number of a character's file at a side, such as C-0417. It comes from the name, so it stays the same from round to round
    /// and says nothing about the player.
    /// </summary>
    public static string Number(string name, ProtoId<WGFileSidePrototype>? side, IPrototypeManager proto)
    {
        // FNV-1a, since string.GetHashCode changes between runs.
        var hash = 2166136261u;
        foreach (var letter in name.Trim().ToUpperInvariant())
        {
            hash = (hash ^ letter) * 16777619u;
        }

        var number = $"{hash % 10000:D4}";
        return side is { } keeper && proto.TryIndex(keeper, out var found) ? $"{found.Letter}-{number}" : number;
    }

    private static List<WGFileAnswer> Answers(WGFileSubject subject, WGPersonalFileData written, IPrototypeManager proto, Func<WGFilePromptPrototype, bool> wanted)
    {
        var prompts = proto.EnumeratePrototypes<WGFilePromptPrototype>().Where(wanted).ToList();
        prompts.Sort(WGFilePromptPrototype.Compare);
        var answers = new List<WGFileAnswer>();
        foreach (var prompt in prompts)
        {
            if (Answer(subject, written, prompt) is { Length: > 0 } text)
                answers.Add(new WGFileAnswer(prompt.ID, text));
        }

        return answers;
    }
}
