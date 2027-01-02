namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>What the steeple's candles say, one after another from the top. Pure, so it can be tested without a round.</summary>
public static class WGSteepleClock
{
    /// <summary>Candles in all, and to a deck: the berths have the highest numbers, the crossing the lowest.</summary>
    public const int Candles = 48, Each = 12;

    /// <summary>All that can be won in one rising, and what each candle out of its order comes to.</summary>
    public static readonly TimeSpan Most = TimeSpan.FromMinutes(15), Fetch = TimeSpan.FromSeconds(30);

    /// <summary>How many candles are lit while the world is up. The last goes out as it sinks.</summary>
    public static int Burning(TimeSpan now, TimeSpan ends, TimeSpan every)
    {
        return every <= TimeSpan.Zero ? 0 : Math.Clamp((int) Math.Ceiling((ends - now) / every), 0, Candles);
    }

    /// <summary>How many candles are lit again while the world is under. The last is lit as the bells begin.</summary>
    public static int Rekindled(TimeSpan now, TimeSpan since, TimeSpan bells)
    {
        return bells <= since ? Candles : Math.Clamp((int) Math.Floor((now - since) / (bells - since) * Candles), 0, Candles);
    }

    /// <summary>The storey a candle is on: 0 for the crossing, 3 for the berths.</summary>
    public static int Storey(int candle) => (candle - 1) / Each;
}
