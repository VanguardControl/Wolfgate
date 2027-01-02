namespace Content.Shared._WG.Planets;

/// <summary>Ground that is the same several times over, one time after the other along a line. Pure.</summary>
public static class WGRepeat
{
    /// <summary>Tiles by which the ends of each time wander to and fro, and its sides, or a straight edge would run across the ground.</summary>
    private const double Ends = 5, Sides = 3;

    /// <summary>Which time a tile belongs to, the first being 0, and -1 for one that lies before them, past them or beside them.</summary>
    /// <param name="at">The tile, from where the line starts.</param>
    /// <param name="step">Tiles from one time to the next.</param>
    /// <param name="from">Tiles along the line at which the first begins.</param>
    /// <param name="times">How many there are.</param>
    /// <param name="half">Tiles to either side of the line that belong to them.</param>
    public static int Which(Vector2i at, Vector2i step, float from, int times, float half)
    {
        var square = (long) step.X * step.X + (long) step.Y * step.Y;
        if (square == 0)
            return -1;

        // Counted in whole numbers, so that a tile and its copies come out the same.
        var length = Math.Sqrt(square);
        var along = (long) at.X * step.X + (long) at.Y * step.Y;
        var off = ((long) at.X * step.Y - (long) at.Y * step.X) / length;
        var into = along - from * length;
        if (into < -Ends * length || into >= (double) square * times || Math.Abs(off) > half + Sides)
            return -1;

        var turn = (along % square + square) % square / (double) square * Math.Tau;
        if (Math.Abs(off) > half + Sides * (0.5 + 0.3 * Math.Sin(turn * 3) + 0.2 * Math.Sin(turn * 7 + 1)))
            return -1;

        var end = Ends * (0.5 + 0.3 * Math.Sin(off * 0.9) + 0.2 * Math.Sin(off * 2.3 + 1));
        var time = (int) Math.Floor((into + end * length) / square);
        return time >= 0 && time < times ? time : -1;
    }

    /// <summary>The tile whose ground a tile has: its own, or that of the first time.</summary>
    public static Vector2i Source(Vector2i at, Vector2i step, float from, int times, float half)
    {
        var time = Which(at, step, from, times, half);
        return time > 0 ? at - step * time : at;
    }
}
