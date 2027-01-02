namespace Content.Shared._WG.Psionics.Lab;

/// <summary>
/// The bed's guess at which way a mind leans, one coarse value for each discipline in the guidebook's order. It is vague
/// on purpose: a lean spills into its neighbours, and the same patient reads a little differently every time.
/// </summary>
public static class WGPatientReading
{
    public const int Axes = 7;

    /// <summary>The highest value an axis can have.</summary>
    public const byte Top = 4;

    /// <summary>What every axis reads for somebody with no lean, and for everyone the bed can't make out.</summary>
    public const byte Flat = 1;

    /// <summary>How much of a lean its two neighbours pick up.</summary>
    private const float Spill = 0.45f;

    /// <summary>The most one session's reading strays, either way. It never lifts a flat reading.</summary>
    public const float Stray = 0.4f;

    /// <summary>How far each depth stands out above flat.</summary>
    private static readonly float[] Lean = { 0f, 0.9f, 1.6f, 2.3f, 3f };

    /// <summary>
    /// The values. <paramref name="clarity"/> thins a lean, from 1 for a settled mind to 0 for nothing at all;
    /// <paramref name="stray"/> is this session's own error, a number from -1 to 1 for each.
    /// </summary>
    public static byte[] Shape(int? primary, int depth, int? secondary, int secondDepth, float clarity, float[] stray)
    {
        var leans = new float[Axes];
        Add(leans, primary, depth);
        Add(leans, secondary, secondDepth);

        var values = new byte[Axes];
        for (var i = 0; i < Axes; i++)
        {
            var value = Flat + leans[i] * Math.Clamp(clarity, 0f, 1f) + stray[i] * Stray;
            values[i] = (byte) Math.Clamp((int) MathF.Round(value), 0, Top);
        }

        return values;
    }

    private static void Add(float[] leans, int? axis, int depth)
    {
        if (axis is not { } at || at < 0 || at >= Axes)
            return;

        var lean = Lean[Math.Clamp(depth, 0, Lean.Length - 1)];
        leans[at] = Math.Max(leans[at], lean);
        foreach (var beside in new[] { (at + 1) % Axes, (at + Axes - 1) % Axes })
        {
            leans[beside] = Math.Max(leans[beside], lean * Spill);
        }
    }
}
