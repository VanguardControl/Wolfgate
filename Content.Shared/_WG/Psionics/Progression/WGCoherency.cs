namespace Content.Shared._WG.Psionics.Progression;

/// <summary>The arithmetic of Coherency: how well two people know each other's quiet, from 0 to 100.</summary>
public static class WGCoherency
{
    public const float Max = 100f;

    /// <summary>How many times on the way to the top the two of them are told.</summary>
    public const int Steps = 4;

    /// <summary>A pair in the one order it is kept in, lower character first.</summary>
    public static (int First, int Second) Pair(int one, int other)
    {
        return one <= other ? (one, other) : (other, one);
    }

    /// <summary>0 for strangers, up to <see cref="Steps"/>.</summary>
    public static int Step(float strength)
    {
        return float.IsFinite(strength) ? (int) (Math.Clamp(strength, 0f, Max) / Max * Steps) : 0;
    }

    /// <summary>What the pair's work is multiplied by. A full bond gives the whole bonus and nothing gives more.</summary>
    public static float Factor(float strength, float bonus)
    {
        return float.IsFinite(strength) ? 1f + Math.Clamp(bonus, 0f, 1f) * Math.Clamp(strength, 0f, Max) / Max : 1f;
    }
}
