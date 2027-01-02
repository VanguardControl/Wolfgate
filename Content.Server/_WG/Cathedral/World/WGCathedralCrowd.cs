namespace Content.Server._WG.Cathedral.World;

/// <summary>What the Shard does about a crowd: its chapels hold for longer, its squads come back, more of its dead get up and its masons are more.</summary>
public static class WGCathedralCrowd
{
    /// <summary>Strokes that a chapel has to be held for before a cut part goes: one, and one more for every 50 people on the world.</summary>
    public static int Strokes(int crowd)
    {
        return 1 + Math.Max(0, crowd) / 50;
    }

    /// <summary>Dead squads that come back on a stroke: none for 30 people or fewer, then one more for every 20, and 6 at most.</summary>
    public static int Squads(int crowd)
    {
        return crowd <= 30 ? 0 : Math.Min(6, 1 + (crowd - 30) / 20);
    }

    /// <summary>The most who got up from its dead that walk about at once: 12 for 30 people or fewer, then one more for every 5.</summary>
    public static int Risen(int crowd)
    {
        return 12 + Math.Max(0, crowd - 30) / 5;
    }

    /// <summary>Chapels that are mended at once: one for every 25 players with a body.</summary>
    public static int Gangs(int playing)
    {
        return Math.Max(1, (playing + 24) / 25);
    }
}
