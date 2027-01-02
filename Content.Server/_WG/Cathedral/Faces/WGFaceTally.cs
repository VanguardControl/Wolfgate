namespace Content.Server._WG.Cathedral.Faces;

/// <summary>What each thing done to the Shard is worth, and who is known by sight for it. Pure.</summary>
public static class WGFaceTally
{
    public const float Pilgrim = 5f, Fighter = 1f, Chapel = 25f, Pew = 2f, Precentor = 30f, Keystone = 40f, Relic = 10f, Freed = 15f;

    /// <summary>From how much on somebody is known, and how many there are of them at once.</summary>
    public const float Known = 20f;
    public const int Most = 3;

    /// <summary>As many as there are walls for portraits: two to a chapel and one in the porch.</summary>
    public const int Walls = 13;

    /// <summary>The share of it all that is still held against somebody at each rise after.</summary>
    public const float Keeps = 0.5f;

    /// <summary>Those who are known, the worst first.</summary>
    public static List<T> Worst<T>(IEnumerable<(T Who, float Points)> all, int most = Most, float from = Known)
    {
        var known = new List<(T Who, float Points)>();
        foreach (var one in all)
        {
            if (one.Points >= from)
                known.Add(one);
        }

        known.Sort((a, b) => b.Points.CompareTo(a.Points));
        return known.GetRange(0, Math.Min(most, known.Count)).ConvertAll(one => one.Who);
    }
}
