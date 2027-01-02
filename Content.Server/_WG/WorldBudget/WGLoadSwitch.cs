namespace Content.Server._WG.WorldBudget;

/// <summary>
/// Something the server does only while it is busy. It comes on as soon as ticks take as long as its limit, and goes off
/// once they have been well below that for a while, so that it doesn't come and go.
/// </summary>
public sealed class WGLoadSwitch
{
    /// <summary>How far below the limit counts as well below, as a share of it.</summary>
    public const float Slack = 0.1f;

    private float _calm;

    public bool On { get; private set; }

    /// <summary>Takes in how long ticks take now. Whether that turned it on or off.</summary>
    /// <param name="tickMs">Milliseconds of work in a tick, on average.</param>
    /// <param name="limitMs">How many of them turn it on. 0 is never.</param>
    /// <param name="seconds">Seconds since the last look.</param>
    /// <param name="calmSeconds">Seconds ticks have to be well below the limit before it goes off.</param>
    public bool Look(float tickMs, float limitMs, float seconds, float calmSeconds)
    {
        var was = On;
        if (!(limitMs > 0f))
            On = false;
        else if (tickMs >= limitMs)
            On = true;

        if (tickMs >= limitMs * (1f - Slack))
            _calm = 0f;
        else if (On && (_calm += seconds) >= calmSeconds)
            On = false;

        return On != was;
    }
}
