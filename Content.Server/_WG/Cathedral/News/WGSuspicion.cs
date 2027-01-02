namespace Content.Server._WG.Cathedral.News;

/// <summary>What a visitor is doing, as far as the Shard's people care.</summary>
[Flags]
public enum WGConduct : ushort
{
    None = 0,
    Robed = 1 << 0,
    Shod = 1 << 1,
    Walks = 1 << 2,
    Runs = 1 << 3,
    Armed = 1 << 4,
    Armoured = 1 << 5,
    Bleeds = 1 << 6,
    EyesShut = 1 << 7,

    /// <summary>Where the place kept for them would be, at its time, or in a file.</summary>
    InLine = 1 << 8,

    /// <summary>In the hand's shadow, or anywhere else too dark to see far.</summary>
    Dark = 1 << 9,

    /// <summary>Without what everybody has with them for the feast.</summary>
    Bare = 1 << 10,

    /// <summary>With a light in their hands.</summary>
    Lit = 1 << 11,

    /// <summary>At the wheel of something with an engine, and inside a mech.</summary>
    Rides = 1 << 12,
    Mech = 1 << 13,

    /// <summary>An animal, whoever is behind its eyes. Nobody minds how it goes.</summary>
    Animal = 1 << 14,
}

/// <summary>How much one of the Shard's people makes of a visitor: a number from 0 to 100 for each it has noticed. Pure functions.</summary>
public static class WGSuspicion
{
    /// <summary>Under the first nobody minds. From it eyes open and beadles ask; from the second a visitor is hunted.</summary>
    public const float Stranger = 30f, Hunted = 70f, Most = 100f;

    /// <summary>From this they stop humming, and nothing more yet.</summary>
    public const float Hushes = 20f;

    /// <summary>The most that is made of one who has no name, and of one who goes round the chapels.</summary>
    public const float NamelessMost = 25f, PenitentMost = 60f;

    /// <summary>What a visitor starts at with those who have been told of them.</summary>
    public const float Told = 50f;

    /// <summary>What is made at the least of one whose portrait hangs near by: they are looked at and asked, and not attacked.</summary>
    public const float Face = 40f;

    /// <summary>Opened eyes shut again under this.</summary>
    public const float Settled = 15f;

    /// <summary>What is forgotten in a second of neither seeing nor hearing them.</summary>
    public const float Fades = 2f;

    /// <summary>Tiles within which a robe is looked at closely.</summary>
    private const float Close = 6f;

    /// <summary>What one word aloud, one whisper, one step on the stroke, one thing broken and one shot are worth.</summary>
    public const float Word = 15f, Whisper = 5f, OnTheStroke = 35f, Broke = 60f, Shot = 100f;

    /// <summary>What a shove is worth to whoever gets it and those beside them.</summary>
    public const float Shove = 40f, ShoveReach = 3f;

    /// <summary>What a scream is worth, and tiles from which it is heard.</summary>
    public const float Scream = 35f, ScreamReach = 14f;

    /// <summary>What a second of an engine adds, and tiles from which it is heard.</summary>
    public const float Engine = 15f, EngineReach = 30f;

    /// <summary>What a right answer takes off, and what saying nothing to a call adds.</summary>
    public const float RightAnswer = -30f, NoAnswer = 10f;

    /// <summary>What standing still through a stroke takes off with everybody near who has noticed them, and something handed over.</summary>
    public const float StoodStill = -15f, Given = -40f;

    /// <summary>What coming upon one of their dead puts on whoever is nearest.</summary>
    public const float Found = 40f;

    /// <summary>Tiles from which each is heard.</summary>
    public const float WordReach = 8f, WhisperReach = 2f, StrokeReach = 14f, BlowReach = 14f, ShotReach = 60f, QuietShotReach = 15f;

    /// <summary>Tiles from which somebody is seen by a light that isn't the colour of the lamps.</summary>
    public const float OwnLight = 14f;

    /// <summary>How far open eyes see on the Shard, by whether the world stands open.</summary>
    public static float Reach(bool beadle, float open)
    {
        return beadle ? 7f + 3f * open : 5f + 2f * open;
    }

    /// <summary>What a second of being seen adds. Only a beadle, who can ask, makes more of somebody who stands still.</summary>
    public static float Seen(WGConduct conduct, float distance, bool beadle)
    {
        // Nobody takes that for one of theirs.
        if ((conduct & WGConduct.Mech) != 0)
            return Most;

        if ((conduct & WGConduct.Animal) != 0)
            return 0f;

        if ((conduct & WGConduct.InLine) != 0 && (conduct & (WGConduct.Armed | WGConduct.Runs)) == 0)
            return -10f;

        var moving = (conduct & (WGConduct.Walks | WGConduct.Runs)) != 0;
        // Somebody looks down, or for what is missing.
        var amiss = (conduct & (WGConduct.Shod | WGConduct.Bare)) != 0 && distance <= Close;
        var robed = (conduct & WGConduct.Robed) != 0;
        var rate = 0f;
        if ((conduct & WGConduct.Runs) != 0)
            rate += 12f;
        else if (robed && !amiss || (conduct & WGConduct.EyesShut) != 0 && moving && distance > Close)
            rate -= 4f;
        else if (moving)
            rate += robed ? 2f : (conduct & WGConduct.Dark) != 0 && distance > Close ? 0f : 3f;
        else if ((conduct & WGConduct.Armed) == 0)
            rate += beadle ? 1f : -2f;

        if ((conduct & WGConduct.Armed) != 0)
            rate += 17f;
        if ((conduct & WGConduct.Armoured) != 0)
            rate += 6f;
        if ((conduct & WGConduct.Bleeds) != 0)
            rate += 5f;
        if ((conduct & WGConduct.Rides) != 0)
            rate += Engine;

        return rate;
    }

    /// <summary>How far a visitor's feet are heard, or what they drive, and what a second of it adds. Nobody hears a walk.</summary>
    public static (float Reach, float Rate) Heard(WGConduct conduct)
    {
        if ((conduct & (WGConduct.Rides | WGConduct.Mech)) != 0 && (conduct & (WGConduct.Walks | WGConduct.Runs)) != 0)
            return (EngineReach, Engine);

        if ((conduct & WGConduct.Runs) != 0)
            return ((conduct & WGConduct.Shod) != 0 ? 10f : 5f, 12f);

        return (conduct & WGConduct.Walks) != 0 && (conduct & WGConduct.Armoured) != 0 ? (8f, 4f) : (0f, 0f);
    }

    /// <summary>The number after a while of whatever a second adds.</summary>
    public static float After(float value, float rate, float seconds)
    {
        return Math.Clamp(value + rate * seconds, 0f, Most);
    }
}
