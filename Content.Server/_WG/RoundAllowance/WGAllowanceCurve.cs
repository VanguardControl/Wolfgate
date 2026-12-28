namespace Content.Server._WG.RoundAllowance;

/// <summary>
/// How pay falls off over a round: in full for the first <paramref name="Step"/> thalers, at the second share for as many
/// again, and at the last share after that. A step of 0 or less sets no limit.
/// </summary>
public readonly record struct WGAllowanceCurve(long Step, float Second, float Last)
{
    /// <summary>What a count is paid in all, from the start of the round.</summary>
    public long Total(long counted)
    {
        if (Step <= 0)
            return counted;

        var full = Math.Min(counted, Step);
        var second = Math.Clamp(counted - Step, 0, Step);
        var rest = Math.Max(0, counted - 2 * Step);
        return full + (long) Math.Round(second * (double) Second + rest * (double) Last);
    }

    /// <summary>What an amount pays on top of a count. The parts of an amount pay the same as all of it at once.</summary>
    public long Pay(long counted, long amount)
    {
        return Total(counted + amount) - Total(counted);
    }

    /// <summary>Which share the next thaler is paid at: 0 in full, 1 the second, 2 the last.</summary>
    public int StepAt(long counted)
    {
        return Step <= 0 || counted < Step ? 0 : counted < 2 * Step ? 1 : 2;
    }

    /// <summary>The share of a step, in percent.</summary>
    public int Percent(int step)
    {
        return step switch
        {
            0 => 100,
            1 => (int) Math.Round(Second * 100),
            _ => (int) Math.Round(Last * 100),
        };
    }

    /// <summary>Thalers still paid at the share a count is at, or null when that is the rest of the round.</summary>
    public long? Left(long counted)
    {
        if (Step <= 0 || StepAt(counted) > 1)
            return null;

        return (StepAt(counted) + 1) * Step - counted;
    }
}
