namespace Content.Client._WG.TitleScreen;

/// <summary>Where each letter of the pixel wordmark sits in its texture, as Tools/_WG/TitleScreen/wordmark.py draws it.</summary>
public static class WGWordmarkLetters
{
    /// <summary>The word, one letter per slice.</summary>
    public const string Word = "WOLFGATE";

    /// <summary>The texture's width, the bloom's room at either end included.</summary>
    public const int Width = 102;

    /// <summary>Where each slice starts, then where the last one ends.</summary>
    /// <remarks>Slices meet in the middle of the gap between two letters, and the end ones take in the bloom.</remarks>
    private static readonly int[] Edges = { 0, 17, 29, 40, 51, 63, 75, 87, Width };

    /// <summary>How many letters there are.</summary>
    public static int Count => Word.Length;

    /// <summary>A letter's slice of the texture, from its left edge to its right.</summary>
    public static (int Left, int Right) Slice(int letter) => (Edges[letter], Edges[letter + 1]);

    /// <summary>The letter at a distance along the texture in its own pixels, or null off either end.</summary>
    public static int? At(float x)
    {
        if (x < 0)
            return null;

        for (var i = 0; i < Count; i++)
        {
            if (x < Edges[i + 1])
                return i;
        }

        return null;
    }
}
