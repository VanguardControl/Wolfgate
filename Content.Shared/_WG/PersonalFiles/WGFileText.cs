using System.Text;
using Content.Shared._WG.ChatFormatting;
using Robust.Shared.Utility;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>
/// The only way to show text from a file: a player's, an entry's or a name. A file keeps text as it was typed, tags included, so
/// anything that reads markup has to get it from here. A label takes <see cref="Message"/> for free text, or its plain text with
/// <see cref="FormattedMessage.FromUnformatted"/>. What goes into other markup, such as a page or a chat line, is
/// <see cref="Markup"/> or, without any formatting, <see cref="Plain"/>.
/// </summary>
public static class WGFileText
{
    /// <summary>The tags that <see cref="Markup"/> writes: the chat's.</summary>
    public static readonly HashSet<string> Tags = new() { "bold", "italic", "bolditalic", "font", WGChatStyleWire.TagName };

    /// <summary>The most letters of one text that move.</summary>
    private const int MovingLetters = 400;

    /// <summary>
    /// The markup for a text with the chat's formatting: |italic|, +bold+, ^small^ and the colour and motion tags. Any other tag,
    /// such as a picture or a link, comes out as the player typed it.
    /// </summary>
    public static string Markup(string text)
    {
        var words = WGChatStyle.LimitMotion(WGChatStyle.Parse(text), MovingLetters);
        var markup = new StringBuilder(text.Length + 32);

        // Line by line: the chat indents the later lines of a styled message, so that none passes for a message of its own.
        var start = 0;
        for (var i = 0; i <= words.Text.Length; i++)
        {
            if (i < words.Text.Length && words.Text[i] != '\n')
                continue;

            if (start > 0)
                markup.Append('\n');

            markup.Append(WGChatEmphasis.Safe(words.Slice(start, i - start)));
            start = i + 1;
        }

        return markup.ToString();
    }

    /// <summary>A text to draw with the chat's formatting. A tag that isn't the chat's never gets in, whatever became of the markup.</summary>
    public static FormattedMessage Message(string text)
    {
        var parsed = FormattedMessage.FromMarkupPermissive(Markup(text));
        var message = new FormattedMessage(parsed.Count);
        for (var i = 0; i < parsed.Count; i++)
        {
            if (parsed[i].Name is not { } tag || Tags.Contains(tag))
                message.PushTag(parsed[i]);
        }

        return message;
    }

    /// <summary>Markup that shows a text exactly as it was typed, with every tag in it as plain letters.</summary>
    public static string Plain(string text)
    {
        return FormattedMessage.EscapeText(text);
    }
}
