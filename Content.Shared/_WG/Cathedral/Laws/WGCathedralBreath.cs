using System.Numerics;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>One of the four voices of the Shard's song.</summary>
public enum WGSongPart : byte
{
    Soprano,
    Alto,
    Tenor,
    Bass,
}

/// <summary>The breath of the Monolithian Shard: pure functions of the time, the same on both sides, so nothing is sent and nothing drifts.</summary>
public static class WGCathedralBreath
{
    /// <summary>Seconds in one breath.</summary>
    public const double Length = 72;

    /// <summary>When in the breath the bell is struck and everyone stands still, until it ends.</summary>
    public const double Stroke = 68;

    /// <summary>Seconds everyone stands still for, whenever it is rung.</summary>
    public const double Lasts = Length - Stroke;

    /// <summary>Seconds into the stroke in which nobody minds a step or a word.</summary>
    public const double Free = 0.5;

    /// <summary>Seconds before the stroke at which the lamps dip, how long that takes and how long to come back after it, and the share of their light that is left.</summary>
    private const double Dips = 0.5, Dipping = 0.25, Rising = 0.5, Dipped = 0.55;

    /// <summary>Seconds for which a part has the tune, and those before the first of them in a breath that is sung backwards.</summary>
    private const double Sings = 16, Rests = 4;

    /// <summary>Who has the tune after whom, as it is sung out.</summary>
    private static readonly WGSongPart[] Order = { WGSongPart.Tenor, WGSongPart.Alto, WGSongPart.Bass, WGSongPart.Soprano };

    /// <summary>Breaths the hand takes to go once round, one for each chapel.</summary>
    public const int Round = 6;

    /// <summary>Seconds the world waits before it opens, and the length of its opening and its closing.</summary>
    private const double OpensAt = 2, Opening = 24, ClosesAt = 47, Closing = 21;

    /// <summary>The steepest the opening ever is, so <see cref="Wind"/> is 1 at its strongest going out.</summary>
    private const double Steepest = 0.078;

    /// <summary>Rank after rank of stones waits this long, and stones of one rank are spread over this long.</summary>
    private const double RankDelay = 2.5, PlaceDelay = 5, Lift = 9;

    /// <summary>Tiles a flake of ash is carried out from the church as the world opens, and home as it closes.</summary>
    public const float Drift = 38.46f;

    /// <summary>Half the width of the hand by the church, and at the edge of the world.</summary>
    private const float HandNear = 7f, HandFar = 3f;

    /// <summary>Seconds into the breath, 0 to 72.</summary>
    public static double At(TimeSpan now)
    {
        var at = now.TotalSeconds % Length;
        return at < 0 ? at + Length : at;
    }

    /// <summary>Which breath it is.</summary>
    public static long Count(TimeSpan now)
    {
        return (long) Math.Floor(now.TotalSeconds / Length);
    }

    /// <summary>How far the world stands open: 0 shut, 1 open.</summary>
    public static float Open(double t)
    {
        return (float) (Ease((t - OpensAt) / Opening) - Ease((t - ClosesAt) / Closing));
    }

    /// <summary>The wind: 1 at its strongest out from the church, about -1.1 at its strongest home.</summary>
    public static float Wind(double t)
    {
        return (float) ((Slope((t - OpensAt) / Opening) / Opening - Slope((t - ClosesAt) / Closing) / Closing) / Steepest);
    }

    /// <summary>The share of its light that a lamp gives. All of them dip just before the stroke, and come back as it ends.</summary>
    public static float Lamps(double t)
    {
        var down = t < Rising ? 1 - t / Rising : Math.Clamp((t - Stroke + Dips) / Dipping, 0, 1);
        return (float) (1 - (1 - Dipped) * down);
    }

    /// <summary>How far a stone is from its grave, 0 to 1. Rank runs from 0 nearest the church to 4; near ones leave first and return last.</summary>
    public static float Out(double t, int rank, float place)
    {
        var gone = Ease((t - 4 - RankDelay * rank - PlaceDelay * place) / Lift);
        var home = Ease((t - 45 - 2 * (4 - rank) - PlaceDelay * place) / Lift);
        return (float) Math.Clamp(gone - home, 0, 1);
    }

    /// <summary>Whether this is the stroke, when all that belong here stand still.</summary>
    public static bool Held(double t)
    {
        return t is >= Stroke and < Length;
    }

    /// <summary>Seconds since somebody rang by hand, or null once those who heard it go on, or if nobody did.</summary>
    public static double? Since(TimeSpan? rung, TimeSpan now)
    {
        return rung is { } at && (now - at).TotalSeconds is var since and >= 0 and < Lasts ? since : null;
    }

    /// <summary>When the next bell is struck; the one just struck while it is still held.</summary>
    public static TimeSpan NextStroke(TimeSpan now)
    {
        return TimeSpan.FromSeconds(Count(now) * Length + Stroke);
    }

    /// <summary>Whose turn it is to have the tune. The even breath is sung out and the odd one backwards.</summary>
    public static WGSongPart? Turn(TimeSpan now)
    {
        var back = Count(now) % 2 != 0;
        var turn = (int) Math.Floor((At(now) - (back ? Rests : 0)) / Sings);
        return turn < 0 || turn >= Order.Length ? null : Order[back ? Order.Length - 1 - turn : turn];
    }

    /// <summary>From when until when a part has the tune: now, if it does, or else the next time.</summary>
    public static (TimeSpan From, TimeSpan To) NextTurn(WGSongPart part, TimeSpan now)
    {
        var place = Array.IndexOf(Order, part);
        for (var breath = Count(now);; breath++)
        {
            var from = breath * Length + (breath % 2 != 0 ? Rests + (Order.Length - 1 - place) * Sings : place * Sings);
            if (now < TimeSpan.FromSeconds(from + Sings))
                return (TimeSpan.FromSeconds(from), TimeSpan.FromSeconds(from + Sings));
        }
    }

    /// <summary>The bearing of the steeple's shadow in radians: over chapel <c>n % 6</c> while breath n is held. With no bell it doesn't rest.</summary>
    public static float Hand(TimeSpan now, IReadOnlyList<float> chapels, bool rests = true)
    {
        if (chapels.Count == 0)
            return 0f;

        var to = Over(now, chapels.Count);
        var from = (to + chapels.Count - 1) % chapels.Count;
        var way = (chapels[to] - chapels[from]) % MathF.Tau;
        if (way <= 0f)
            way += MathF.Tau;

        return chapels[from] + way * (float) Math.Min(1, At(now) / (rests ? Stroke : Length));
    }

    /// <summary>The chapel the hand rests on at the end of this breath.</summary>
    public static int Over(TimeSpan now, int chapels)
    {
        return (int) (((Count(now) % chapels) + chapels) % chapels);
    }

    /// <summary>Whether a place, measured from the church, lies in the hand.</summary>
    public static bool InHand(Vector2 at, TimeSpan now, IReadOnlyList<float> chapels, float radius = 320f, bool rests = true)
    {
        var bearing = Hand(now, chapels, rests);
        var along = new Vector2(MathF.Cos(bearing), MathF.Sin(bearing));
        var distance = Vector2.Dot(at, along);
        return distance > 0f && MathF.Abs(at.X * along.Y - at.Y * along.X) <= HandWidth(distance, radius);
    }

    /// <summary>Half the hand's width at a distance from the church.</summary>
    public static float HandWidth(float distance, float radius = 320f)
    {
        return HandNear + (HandFar - HandNear) * Math.Clamp(distance / radius, 0f, 1f);
    }

    /// <summary>When the hand next rests over a chapel; the rest it is in, if it is there now.</summary>
    public static TimeSpan OverNext(int chapel, TimeSpan now, int chapels = Round)
    {
        var wait = ((chapel - Over(now, chapels)) % chapels + chapels) % chapels;
        return TimeSpan.FromSeconds((Count(now) + wait) * Length + Stroke);
    }

    /// <summary>The five ranks of stones: even bands of distance from the church.</summary>
    public static int Rank(float distance, float radius = 320f)
    {
        return Math.Clamp((int) (distance / radius * 5f), 0, 4);
    }

    private static double Ease(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * x * (x * (6 * x - 15) + 10);
    }

    private static double Slope(double x)
    {
        return x is <= 0 or >= 1 ? 0 : 30 * x * x * (x - 1) * (x - 1);
    }
}
