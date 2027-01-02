using System.Text;

namespace Content.Shared._WG.Psionics.Response;

/// <summary>
/// Silence code. Every letter becomes a hexagon with some of its edges missing, drawn by the module's
/// own typeface. The code is a real one, so it can be learned; a sealed message is scrambled first and cannot be.
/// </summary>
public static class WGSilenceCode
{
    /// <summary>The font prototype that draws it.</summary>
    public const string Font = "WGSilenceCode";

    /// <summary>The order the typeface counts in. Must match Tools/_WG/Psionics/gen_silence_code.py.</summary>
    private const string Symbols = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,?!-':";
    private const int Letters = 26;
    private const int Digits = 10;
    private const int HighBase = 0xE000;
    private const int LowBase = 0xE080;

    /// <summary>The size of type the space above a line of shapes is written in.</summary>
    private const int GapSize = 6;

    /// <summary>
    /// Turns words into shapes. Letters alternate between a high and a low form, so a word reads as a strip of
    /// honeycomb. With a seal, every letter and digit is swapped for another at random and nobody can read it back.
    /// </summary>
    public static string Encode(string text, int? seal = null)
    {
        var random = seal is { } seed ? new System.Random(seed) : null;
        var builder = new StringBuilder(text.Length);
        var place = 0;
        foreach (var raw in text)
        {
            if (raw == '\n')
            {
                builder.Append('\n');
                place = 0;
                continue;
            }

            if (char.IsWhiteSpace(raw))
            {
                builder.Append(' ');
                place = 0;
                continue;
            }

            var index = Symbols.IndexOf(char.ToUpperInvariant(raw));
            if (index < 0)
                index = Symbols.Length;
            else if (random != null && index < Letters)
                index = random.Next(Letters);
            else if (random != null && index < Letters + Digits)
                index = Letters + random.Next(Digits);

            builder.Append((char) ((place % 2 == 0 ? HighBase : LowBase) + index));
            place++;
        }

        return builder.ToString();
    }

    /// <summary>
    /// Shapes as markup, in a colour, to start a line with. They open with a sliver of space: a line stands only as
    /// far below the last as the type its line break was written in, and shapes stand taller than letters.
    /// </summary>
    public static string Markup(string shapes, Color colour, int size = 18)
    {
        return $"[font=\"{Font}\" size={GapSize}]\n[/font]"
               + $"[font=\"{Font}\" size={size}][color={colour.ToHexNoAlpha()}]{shapes}[/color][/font]";
    }
}
