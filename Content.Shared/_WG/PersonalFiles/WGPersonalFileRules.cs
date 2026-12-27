using System.Text;
using System.Text.RegularExpressions;
using Content.Shared._WG.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>What a personal file may hold. Every write goes through here, on the client before sending and on the server on arrival.</summary>
public static class WGPersonalFileRules
{
    /// <summary>The most letters in the words of a false fact.</summary>
    public const int MaxFactWords = 200;

    /// <summary>The most letters in an entry. The column holds no more.</summary>
    public const int MaxEntryText = 1000;

    /// <summary>The most letters in the name or title an entry is signed with.</summary>
    public const int MaxSignature = 128;

    /// <summary>The most entries a player can keep in one file.</summary>
    public const int MaxKept = 60;

    /// <summary>The most entries one player can write in <see cref="EntryWindow"/>.</summary>
    public const int EntriesInWindow = 3;

    public static readonly TimeSpan EntryWindow = TimeSpan.FromMinutes(1);

    /// <summary>How long a player has to say whether an entry stays.</summary>
    public static readonly TimeSpan DecideWithin = TimeSpan.FromDays(14);

    public static readonly WGFileKind[] Kinds = { WGFileKind.Personnel, WGFileKind.Medical, WGFileKind.Security, WGFileKind.Private };

    public static readonly WGFileFact[] Facts =
        { WGFileFact.BloodType, WGFileFact.Allergies, WGFileFact.Augments, WGFileFact.Biotype, WGFileFact.Traits };

    /// <summary>The chat's and paper's formatting. Every other tag, such as a picture or a link, is shown as typed.</summary>
    private static readonly HashSet<string> Formatting = new(StringComparer.OrdinalIgnoreCase)
    {
        "bold", "italic", "bolditalic", "head", "bullet", "color", "gradient", "rainbow", "shake", "wave", "scramble",
    };

    private static readonly Regex Tag = new(@"\G\[(?>\s*)/?(?>\s*)(\p{L}(?>[\p{L}\p{Nd}]*))(?>[^\[\]]*)\]");
    private static readonly Regex Link = new(@"(?:\b[a-z][a-z0-9+.\-]{1,10}://|\bwww\.)\S*", RegexOptions.IgnoreCase);

    /// <summary>
    /// A copy of a file with only what may be in it: known prompts, sides and facts, texts within their limits, no control
    /// characters, no pictures and no links. Clean text comes back unchanged. Null and anything else a crafted message holds is
    /// left out.
    /// </summary>
    public static WGPersonalFileData Clean(WGPersonalFileData? file, IPrototypeManager proto, int maxLength)
    {
        if (file == null)
            return new WGPersonalFileData();

        var clean = new WGPersonalFileData { CardFacts = new HashSet<WGFileFact>() };
        foreach (var kind in Kinds)
        {
            if (file.Texts != null && file.Texts.TryGetValue(kind, out var typed) && CleanText(typed, maxLength, true) is { Length: > 0 } text)
                clean.Texts[kind] = text;
        }

        foreach (var (id, typed) in file.Answers ?? new())
        {
            if (Prompt(id, proto) is { } prompt && CleanText(typed, prompt.MaxLength, false) is { Length: > 0 } text)
                clean.Answers[prompt.ID] = text;
        }

        foreach (var fact in Facts)
        {
            if (file.Facts != null && file.Facts.TryGetValue(fact, out var line) && CleanFact(line) is { } stated)
                clean.Facts[fact] = stated;

            if (file.CardFacts != null && file.CardFacts.Contains(fact))
                clean.CardFacts.Add(fact);
        }

        foreach (var id in file.Sides ?? new())
        {
            if (WGLegacyPrototypeIds.Resolve(WGLegacyPrototypeIds.FileSides, id.Id) is { Length: > 0 } side && proto.HasIndex<WGFileSidePrototype>(side))
                clean.Sides.Add(side);
        }

        foreach (var id in file.CardPrompts ?? new())
        {
            if (Prompt(id, proto) is { Card: true } prompt)
                clean.CardPrompts.Add(prompt.ID);
        }

        return clean;
    }

    /// <summary>
    /// Typed text as a file holds it: trimmed, cut to <paramref name="max"/>, on one line unless <paramref name="lines"/>, with
    /// links taken out and every tag but the chat's formatting turned into plain text.
    /// </summary>
    public static string CleanText(string? typed, int max, bool lines)
    {
        if (string.IsNullOrEmpty(typed) || max <= 0)
            return string.Empty;

        return EscapeTags(Link.Replace(Printable(typed, max, lines), string.Empty).Trim(), max).Trim();
    }

    /// <summary>What an entry is by now: one the player never decided on is dropped after <see cref="DecideWithin"/>.</summary>
    public static WGFileEntryState StateAt(WGFileEntryState state, DateTime written, DateTime now)
    {
        return state == WGFileEntryState.Undecided && now - written > DecideWithin ? WGFileEntryState.Dropped : state;
    }

    /// <summary>The part an entry goes in, whose access it takes to write it.</summary>
    public static WGFileKind PartOf(WGFileEntryKind kind)
    {
        return kind switch
        {
            WGFileEntryKind.MedicalNote => WGFileKind.Medical,
            WGFileEntryKind.Charge => WGFileKind.Security,
            _ => WGFileKind.Personnel,
        };
    }

    private static WGFilePromptPrototype? Prompt(ProtoId<WGFilePromptPrototype> id, IPrototypeManager proto)
    {
        return WGLegacyPrototypeIds.Resolve(WGLegacyPrototypeIds.FilePrompts, id.Id) is { Length: > 0 } current
               && proto.TryIndex<WGFilePromptPrototype>(current, out var prompt)
            ? prompt
            : null;
    }

    /// <summary>A statement as it is saved, or null for a fact that is on file as it is. A false one without words is left out.</summary>
    private static WGFactLine? CleanFact(WGFactLine line)
    {
        switch (line.Statement)
        {
            case WGFactStatement.LeftOut:
                return new WGFactLine(WGFactStatement.LeftOut, string.Empty);
            case WGFactStatement.False:
                var words = CleanText(line.Words, MaxFactWords, false);
                return new WGFactLine(words.Length > 0 ? WGFactStatement.False : WGFactStatement.LeftOut, words);
            default:
                return null;
        }
    }

    /// <summary>The text without control characters, halves of characters and marks that turn the reading direction.</summary>
    private static string Printable(string typed, int max, bool lines)
    {
        var text = new StringBuilder(Math.Min(typed.Length, max));
        for (var i = 0; i < typed.Length && text.Length < max; i++)
        {
            var character = typed[i];
            if (char.IsHighSurrogate(character))
            {
                if (i + 1 < typed.Length && char.IsLowSurrogate(typed[i + 1]) && text.Length + 2 <= max)
                {
                    text.Append(character);
                    text.Append(typed[i + 1]);
                    i++;
                }

                continue;
            }

            if (character is '\n' or '\t')
                text.Append(lines && character == '\n' ? '\n' : ' ');
            else if (!char.IsControl(character) && !char.IsLowSurrogate(character)
                     && character is not (>= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))
                text.Append(character);
        }

        return text.ToString();
    }

    /// <summary>Puts a backslash before every bracket that opens anything but the chat's formatting.</summary>
    private static string EscapeTags(string text, int max)
    {
        if (!text.Contains('['))
            return text;

        var escaped = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            var length = 1;
            var bare = false;
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\\' or '[' or ']' or '/')
            {
                length = 2;
            }
            else if (text[i] == '[')
            {
                var tag = Tag.Match(text, i);
                bare = !tag.Success || !Formatting.Contains(tag.Groups[1].Value);
                if (!bare)
                    length = tag.Length;
            }

            if (escaped.Length + length + (bare ? 1 : 0) > max)
                break;

            if (bare)
                escaped.Append('\\');

            escaped.Append(text, i, length);
            i += length;
        }

        return escaped.ToString();
    }
}
