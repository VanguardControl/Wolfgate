using Content.Shared._WG.Cathedral.Land;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>The stems of the song: four parts, the octave, the chord, the humming on the road, the alarm and the whole of it from its sky.</summary>
public enum WGSongStem : byte
{
    Soprano,
    Alto,
    Tenor,
    Bass,
    Profondo,
    Organ,
    Road,
    Wrath,
    Far,
}

/// <summary>The Shard's song: three settings of two breaths each, by the clock. Pure functions for both sides.</summary>
public static class WGCathedralSong
{
    /// <summary>Seconds in a setting: two breaths.</summary>
    public const double Length = WGCathedralBreath.Length * 2;

    public const int Settings = 3, Stems = 9;

    /// <summary>Seconds in which the song breaks off at the alarm, and after which the men's voices come in.</summary>
    public const float BreaksOff = 0.8f, Bare = 8f;

    /// <summary>The floor of the steeple on which it isn't heard any more, unless it is the alarm.</summary>
    private const int Top = 4;

    /// <summary>The Drift from which a visitor's own part begins to be heard, and at which nothing is missing any more.</summary>
    private const float PartFrom = 20f, PartWhole = 90f;

    /// <summary>Metres from the world within which all of it is heard, from which none is while the pews are empty, and how much further full ones carry it.</summary>
    private const float Close = 1200f, Gone = 5000f, Fuller = 3000f;

    /// <summary>The least that is heard of it in its own pocket, and how much of it comes out while the world is shut.</summary>
    private const float AtHome = 0.6f, Shut = 0.55f;

    /// <summary>Which setting is being sung, and how far into it they are.</summary>
    public static (int Setting, double Into) At(TimeSpan now)
    {
        var into = now.TotalSeconds % Length;
        return ((int) (Math.Floor(now.TotalSeconds / Length) % Settings), into);
    }

    /// <summary>
    /// Whether the clock has jumped between two frames, as when a replay is wound on or back, so that the song has to start over.
    /// While states from the server are late a client's clock steps back too, but only by milliseconds.
    /// </summary>
    public static bool Jumped(TimeSpan now, TimeSpan last, float frameTime) => Math.Abs((now - last).TotalSeconds) > frameTime + 1f;

    /// <summary>Loudness of each stem at a place, 0 to 1. Distance is in tiles from the church, filled is how full the pews are.</summary>
    public static void Levels(Span<float> gains, WGCathedralPlace place, int index, float distance, float filled = 0.25f, WGChoirSides silent = WGChoirSides.None,
        bool alarm = false)
    {
        // It isn't heard in the marsh, whatever is sung.
        if (place == WGCathedralPlace.Marsh)
        {
            gains.Clear();
            return;
        }

        // The road, the chapels and the villages sing by themselves; what comes from the church comes from its choir.
        var choir = place is WGCathedralPlace.Church or WGCathedralPlace.Steeple or WGCathedralPlace.Crypts or WGCathedralPlace.Fields;
        if (alarm)
        {
            // Everybody stops where they are and sings the alarm, and nothing else is heard with it.
            gains.Clear();
            gains[(int) WGSongStem.Wrath] = choir && silent == WGChoirSides.Both ? 0f : Wrath(place, index, Far(distance, filled));
            return;
        }

        From(gains, place, index, distance, filled);
        if (silent == WGChoirSides.None || !choir)
            return;

        if ((silent & WGChoirSides.Left) != 0)
            gains[(int) WGSongStem.Tenor] = gains[(int) WGSongStem.Soprano] = 0f;
        if ((silent & WGChoirSides.Right) != 0)
            gains[(int) WGSongStem.Bass] = gains[(int) WGSongStem.Alto] = gains[(int) WGSongStem.Profondo] = 0f;
        if (silent == WGChoirSides.Both)
            gains[(int) WGSongStem.Organ] = 0f;
    }

    /// <summary>From the church it carries a long way over open ground, and further the more there are.</summary>
    private static float Far(float distance, float filled) => MathF.Exp(-Math.Max(0f, distance - 50f) / (55f * (0.75f + filled)));

    /// <summary>It is sung to whoever is being looked for, so it is heard everywhere.</summary>
    private static float Wrath(WGCathedralPlace place, int index, float far)
    {
        return place switch
        {
            WGCathedralPlace.Church => 1f,
            WGCathedralPlace.Steeple => MathF.Pow(0.66f, Math.Max(1, index)),
            WGCathedralPlace.Crypts => 0.5f,
            _ => Math.Max(0.45f, 0.9f * far),
        };
    }

    private static void From(Span<float> gains, WGCathedralPlace place, int index, float distance, float filled)
    {
        // The low voices carry furthest.
        var far = Far(distance, filled);
        gains.Clear();
        switch (place)
        {
            case WGCathedralPlace.Church:
                gains.Fill(1f);
                gains[(int) WGSongStem.Organ] = 0.8f;
                gains[(int) WGSongStem.Road] = gains[(int) WGSongStem.Wrath] = gains[(int) WGSongStem.Far] = 0f;
                return;
            case WGCathedralPlace.Steeple when index >= Top:
                return;
            case WGCathedralPlace.Steeple:
                // A third softer with each floor.
                gains.Fill(MathF.Pow(0.66f, Math.Max(1, index)));
                gains[(int) WGSongStem.Road] = gains[(int) WGSongStem.Wrath] = gains[(int) WGSongStem.Far] = 0f;
                return;
            case WGCathedralPlace.Crypts:
                gains[(int) WGSongStem.Bass] = 0.35f;
                gains[(int) WGSongStem.Profondo] = 0.9f;
                gains[(int) WGSongStem.Organ] = 0.2f;
                return;
        }

        gains[(int) WGSongStem.Soprano] = 0.06f * far;
        gains[(int) WGSongStem.Alto] = 0.16f * far;
        gains[(int) WGSongStem.Tenor] = 0.28f * far;
        gains[(int) WGSongStem.Bass] = 0.34f * far;
        gains[(int) WGSongStem.Profondo] = 0.40f * far;
        gains[(int) WGSongStem.Organ] = 0.20f * far;
        switch (place)
        {
            case WGCathedralPlace.Road:
                gains[(int) WGSongStem.Road] = 0.8f;
                break;
            case WGCathedralPlace.Village:
                gains[(int) WGSongStem.Alto] = Math.Max(gains[(int) WGSongStem.Alto], 0.3f);
                gains[(int) WGSongStem.Tenor] = Math.Max(gains[(int) WGSongStem.Tenor], 0.3f);
                gains[(int) WGSongStem.Road] = 0.15f;
                break;
            case WGCathedralPlace.Yard:
                gains[(int) WGSongStem.Soprano] = Math.Max(gains[(int) WGSongStem.Soprano], 0.38f);
                break;
            case WGCathedralPlace.Chapel:
                // Each of the six has the keeping of one of them.
                gains[index % 6] = 0.85f;
                gains[(int) WGSongStem.Organ] = Math.Max(gains[(int) WGSongStem.Organ], 0.3f);
                break;
        }
    }

    /// <summary>How much of it is heard from a sky the world hangs in, 0 to 1, by the way there in metres. In its own pocket it is heard from anywhere.</summary>
    public static float Near(float distance, float filled, bool home)
    {
        var near = Math.Clamp(1f - (distance - Close) / (Gone + Fuller * filled - Close), 0f, 1f);
        return Math.Max(near * near, home ? AtHome : 0f);
    }

    /// <summary>How much of it comes out of the world, 0 to 1: it swells as the world opens.</summary>
    public static float Swell(TimeSpan now) => Shut + (1f - Shut) * WGCathedralBreath.Open(WGCathedralBreath.At(now));

    /// <summary>How much of a visitor's own part they hear, 0 to 1, by their Drift.</summary>
    public static float Missing(float drift)
    {
        return Math.Clamp((drift - PartFrom) / (PartWhole - PartFrom), 0f, 1f);
    }
}
