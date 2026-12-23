namespace Content.Shared._WG.Moyo;

/// <summary>
/// How each mood pulses, as a share of the torch's energy over time. Keep every pulse at least 0.6 s from the next, over
/// the end of the period too: faster flicker is dangerous to photosensitive players, and the limit is two a second.
/// </summary>
public static class WGMoyoMoodPattern
{
    /// <summary>How much of a pulse is left when bright flashes are softened.</summary>
    private const float SoftShare = 0.3f;

    /// <summary>A pulse: when it peaks, how long it takes to come and to go, and how much light it adds or takes.</summary>
    private readonly record struct Pulse(double At, double Half, float Change);

    /// <summary>The light between pulses, the pulses and the seconds until they repeat.</summary>
    private sealed record Pattern(double Period, float Rest, Pulse[] Pulses);

    private static readonly Dictionary<WGMoyoMood, Pattern> Patterns = new()
    {
        [WGMoyoMood.Calm] = new Pattern(5, 0.55f, new[] { new Pulse(2.5, 2.5, 0.45f) }),
        [WGMoyoMood.Playful] = new Pattern(2.4, 0.5f, new[]
        {
            new Pulse(0.4, 0.3, 0.5f), new Pulse(1.0, 0.3, 0.5f), new Pulse(1.6, 0.3, 0.5f),
        }),
        [WGMoyoMood.Scared] = new Pattern(4.1, 0.9f, new[]
        {
            new Pulse(0.3, 0.2, -0.6f), new Pulse(0.95, 0.25, -0.4f), new Pulse(1.9, 0.2, -0.6f),
            new Pulse(2.5, 0.3, -0.5f), new Pulse(3.5, 0.2, -0.6f),
        }),
        [WGMoyoMood.Sad] = new Pattern(8, 0.25f, new[] { new Pulse(4, 4, 0.15f) }),
        [WGMoyoMood.Danger] = new Pattern(3, 0.35f, new[] { new Pulse(0.3, 0.2, 0.65f), new Pulse(0.9, 0.2, 0.65f) }),
    };

    /// <summary>The share of its energy the torch burns at, this many seconds in. Softened, the pulses are faint.</summary>
    public static float GetLevel(WGMoyoMood mood, double seconds, bool soft)
    {
        if (!Patterns.TryGetValue(mood, out var pattern))
            return 1f;

        var time = seconds % pattern.Period;
        var change = 0f;
        foreach (var pulse in pattern.Pulses)
        {
            var away = Math.Abs(time - pulse.At) / pulse.Half;
            if (away < 1.0)
                change += pulse.Change * 0.5f * (1f + MathF.Cos(MathF.PI * (float) away));
        }

        return pattern.Rest + (soft ? change * SoftShare : change);
    }
}