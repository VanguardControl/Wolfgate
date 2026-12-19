using System.Text.RegularExpressions;
using Content.Client._WG.Guidebook.Glossary;
using Content.Client._WG.Guidebook.Links;

namespace Content.Client._WG.Guidebook.Editing;

/// <summary>A page title found as plain words in a page, not linked yet.</summary>
public sealed record WGGuideLinkSuggestion(string Id, string Title, int Start, int Length);

/// <summary>An edit to the editor's text and where the selection ends up.</summary>
public readonly record struct WGGuideMarkupEdit(string Text, int SelectionStart, int SelectionEnd);

/// <summary>Text edits for the page editor's toolbar, and the plain-text link suggestions. No controls.</summary>
public static class WGGuideEditorMarkup
{
    /// <summary>At most this many link suggestions are offered at once.</summary>
    public const int MaxSuggestions = 6;

    /// <summary>Titles shorter than this are too likely to be ordinary words.</summary>
    public const int MinTitleLength = 4;

    /// <summary>
    /// Puts <paramref name="open"/> and <paramref name="close"/> around the selection, or around
    /// <paramref name="placeholder"/> at the cursor when nothing is selected, and selects what is inside.
    /// </summary>
    public static WGGuideMarkupEdit Wrap(string text, int start, int end, string open, string close, string placeholder)
    {
        (start, end) = Order(text, start, end);
        var inner = end > start ? text.Substring(start, end - start) : placeholder;
        var result = string.Concat(new[] { text.Substring(0, start), open, inner, close, text.Substring(end) });
        var innerStart = start + open.Length;
        return new WGGuideMarkupEdit(result, innerStart, innerStart + inner.Length);
    }

    /// <summary>
    /// Like <see cref="Wrap"/> for block tags: the open and close tags go on lines of their own, and the selection's
    /// lines are indented two spaces inside them.
    /// </summary>
    public static WGGuideMarkupEdit Block(string text, int start, int end, string open, string close, string placeholder)
    {
        (start, end) = Order(text, start, end);
        var inner = end > start ? text.Substring(start, end - start) : placeholder;
        var indented = "  " + inner.TrimEnd('\n').Replace("\n", "\n  ");
        var before = start > 0 && text[start - 1] != '\n' ? "\n" : string.Empty;
        var after = end < text.Length && text[end] != '\n' ? "\n" : string.Empty;
        var block = string.Concat(new[] { before, open, "\n", indented, "\n", close, after });
        var result = string.Concat(text.Substring(0, start), block, text.Substring(end));
        var innerStart = start + before.Length + open.Length + 1;
        return new WGGuideMarkupEdit(result, innerStart, innerStart + indented.Length);
    }

    /// <summary>Puts each selected line, or the placeholder, in its own <c>Box</c> inside a <c>Steps</c> tag.</summary>
    public static WGGuideMarkupEdit Steps(string text, int start, int end, string placeholder)
    {
        (start, end) = Order(text, start, end);
        var inner = end > start ? text.Substring(start, end - start) : placeholder;
        var lines = new List<string>();
        foreach (var line in inner.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0)
                lines.Add(string.Concat("<Box HorizontalAlignment=\"Left\">", trimmed, "</Box>"));
        }

        if (lines.Count == 0)
            lines.Add(string.Concat("<Box HorizontalAlignment=\"Left\">", placeholder, "</Box>"));

        // The selection gives way to the steps, which go in as the block's placeholder.
        var without = string.Concat(text.Substring(0, start), text.Substring(end));
        return Block(without, start, start, "<Steps>", "</Steps>", string.Join("\n", lines));
    }

    /// <summary>Puts <paramref name="prefix"/> at the start of the cursor's line, replacing a heading or list mark already there.</summary>
    public static WGGuideMarkupEdit PrefixLine(string text, int cursor, string prefix)
    {
        cursor = Math.Clamp(cursor, 0, text.Length);
        var lineStart = cursor == 0 ? 0 : text.LastIndexOf('\n', cursor - 1) + 1;
        var markEnd = lineStart;
        while (markEnd < text.Length && text[markEnd] is '#' or '-')
        {
            markEnd++;
        }

        while (markEnd < text.Length && text[markEnd] == ' ')
        {
            markEnd++;
        }

        var result = string.Concat(text.Substring(0, lineStart), prefix, text.Substring(markEnd));
        var moved = Math.Max(lineStart + prefix.Length, cursor - (markEnd - lineStart) + prefix.Length);
        return new WGGuideMarkupEdit(result, moved, moved);
    }

    /// <summary>Inserts text at the cursor, replacing the selection, and puts the cursor after it.</summary>
    public static WGGuideMarkupEdit Insert(string text, int start, int end, string insert)
    {
        (start, end) = Order(text, start, end);
        var result = string.Concat(text.Substring(0, start), insert, text.Substring(end));
        return new WGGuideMarkupEdit(result, start + insert.Length, start + insert.Length);
    }

    /// <summary>A text link's markup, with the quotes in its label and target taken out.</summary>
    public static string TextLink(string label, string target)
    {
        return string.Concat(new[] { "[textlink=\"", label.Replace("\"", "'"), "\" link=\"", target.Replace("\"", string.Empty), "\"]" });
    }

    /// <summary>
    /// Page titles that appear as whole words in the page's plain text (outside tags, headings, links and comments),
    /// whose page it doesn't already link to, first use of each, longest titles first.
    /// </summary>
    public static List<WGGuideLinkSuggestion> LinkSuggestions(string text, IEnumerable<(string Id, string Title)> pages,
        string selfId, ICollection<string> linked)
    {
        var spans = PlainSpans(text);
        var found = new List<WGGuideLinkSuggestion>();
        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var ordered = new List<(string Id, string Title)>(pages);
        ordered.Sort((a, b) => b.Title.Length.CompareTo(a.Title.Length));
        foreach (var (id, title) in ordered)
        {
            if (found.Count >= MaxSuggestions)
                break;

            if (id == selfId || linked.Contains(id) || title.Trim().Length < MinTitleLength || !seenTitles.Add(title.Trim()))
                continue;

            var pattern = new Regex(string.Concat(@"(?<![\w'])", Regex.Escape(title.Trim()).Replace("\\ ", "[ \\t]+"), @"(?![\w'])"),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            foreach (var (start, end) in spans)
            {
                var match = pattern.Match(text, start, end - start);
                if (!match.Success || Overlaps(found, match.Index, match.Length))
                    continue;

                found.Add(new WGGuideLinkSuggestion(id, title.Trim(), match.Index, match.Length));
                break;
            }
        }

        found.Sort((a, b) => a.Start.CompareTo(b.Start));
        return found;
    }

    /// <summary>Wraps a suggestion's words in a text link to its page.</summary>
    public static string AcceptSuggestion(string text, WGGuideLinkSuggestion suggestion)
    {
        if (suggestion.Start < 0 || suggestion.Start + suggestion.Length > text.Length)
            return text;

        var words = text.Substring(suggestion.Start, suggestion.Length);
        return string.Concat(
            text.Substring(0, suggestion.Start),
            TextLink(words, suggestion.Id),
            text.Substring(suggestion.Start + suggestion.Length));
    }

    /// <summary>The stretches of the text a reader sees as plain words, between what the glossary filter protects.</summary>
    public static List<(int Start, int End)> PlainSpans(string text)
    {
        var spans = new List<(int Start, int End)>();
        var position = 0;
        foreach (var (start, end) in WGGuideMarkupScan.ProtectedRanges(text))
        {
            if (start > position)
                spans.Add((position, start));
            position = Math.Max(position, end);
        }

        if (position < text.Length)
            spans.Add((position, text.Length));

        return spans;
    }

    private static bool Overlaps(List<WGGuideLinkSuggestion> found, int start, int length)
    {
        foreach (var other in found)
        {
            if (start < other.Start + other.Length && other.Start < start + length)
                return true;
        }

        return false;
    }

    private static (int, int) Order(string text, int start, int end)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);
        return start <= end ? (start, end) : (end, start);
    }
}
