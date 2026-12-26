namespace Content.Client._WG.VerbMenu;

/// <summary>Fits the name of a quick button into its width, on up to two lines.</summary>
public static class WGVerbQuickText
{
    /// <summary>The name on one line or two, and with an ellipsis only if it is too long for two.</summary>
    /// <param name="measure">How wide a text is, in the unit of <paramref name="width"/>.</param>
    /// <param name="cut">Whether part of the name is missing.</param>
    public static string Fit(string name, float width, Func<string, float> measure, out bool cut)
    {
        cut = false;
        if (measure(name) <= width)
            return name;

        // Two lines as even as they get, and the last space of a line that has to be cut anyway.
        string? even = null;
        var narrowest = width;
        var full = -1;
        for (var i = name.IndexOf(' '); i >= 0; i = name.IndexOf(' ', i + 1))
        {
            var first = measure(name.Substring(0, i));
            if (first > width)
                break;

            full = i;
            var wider = MathF.Max(first, measure(name.Substring(i + 1)));
            if (wider > narrowest)
                continue;

            narrowest = wider;
            even = name.Substring(0, i) + "\n" + name.Substring(i + 1);
        }

        if (even != null)
            return even;

        cut = true;
        return full > 0
            ? name.Substring(0, full) + "\n" + Cut(name.Substring(full + 1), width, measure)
            : Cut(name, width, measure);
    }

    private static string Cut(string text, float width, Func<string, float> measure)
    {
        for (var length = text.Length - 1; length > 0; length--)
        {
            if (char.IsHighSurrogate(text[length - 1]))
                continue;

            var shorter = text.Substring(0, length).TrimEnd() + "\u2026";
            if (measure(shorter) <= width)
                return shorter;
        }

        return "\u2026";
    }
}
