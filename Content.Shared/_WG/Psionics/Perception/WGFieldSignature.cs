namespace Content.Shared._WG.Psionics.Perception;

/// <summary>
/// How strongly a machine stands out in the field. It follows the power passing through it, so nothing has to be tagged
/// by hand: each step is ten times the one before, one for each edge of the hexagon.
/// </summary>
public static class WGFieldSignature
{
    public const byte Steps = 6;

    /// <summary>Where the second step begins, in watts.</summary>
    public const float Second = 100f;

    /// <summary>The step of something live, 1 to <see cref="Steps"/>. Live and idle is still a 1.</summary>
    public static byte Step(float watts)
    {
        byte step = 1;
        for (var next = Second; step < Steps && watts >= next; next *= 10f)
            step++;

        return step;
    }

    /// <summary>What a strength feels like in words.</summary>
    public static string Words(byte strength)
    {
        return Loc.GetString($"wg-field-strength-{Math.Clamp(strength, (byte) 1, Steps)}");
    }
}
