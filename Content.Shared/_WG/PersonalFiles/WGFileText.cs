using System.Text;
using Content.Shared._WG.ChatFormatting;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>Shows free text from a file, the only way there is to do it.</summary>
public static class WGFileText
{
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
}
