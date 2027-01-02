using System.Numerics;
using Content.Shared._WG.Planets;

namespace Content.Shared._WG.Cathedral.Strange;

/// <summary>The road that repeats for whoever runs on it: three identical thirds, so moving somebody by one can't be seen. Pure.</summary>
public static class WGLongRoad
{
    /// <summary>Tiles from the middle of the church to where the stretch begins.</summary>
    public const int From = 84;

    /// <summary>Tiles from the middle of the road within which somebody is on it.</summary>
    public const float Half = 9f;

    /// <summary>Tiles past the middle third's ends that somebody can still be put back from.</summary>
    public const float Spare = 9f;

    /// <summary>Tiles to either side of its middle that are the same as well: as far as anybody on it can see.</summary>
    public const float Sight = 26f;

    /// <summary>How often the ground is the same: once more than the road, for whoever sees past its end.</summary>
    private const int Times = 4;

    /// <summary>What somebody can have walked themselves in the frame in which they are put back, in tiles.</summary>
    private const float Own = 2f;

    /// <summary>Has the ground grow the same by each third of the road.</summary>
    public static WGBiomeRepeatLayer Ground(Vector2i middle, Vector2i third)
    {
        return new WGBiomeRepeatLayer { Origin = middle, Step = third, From = From, Times = Times, Half = Sight };
    }

    /// <summary>The tile that another by the road is a copy of, or the tile itself. Both are counted from the middle of the church.</summary>
    public static Vector2i Source(Vector2i tile, Vector2i third)
    {
        return WGRepeat.Source(tile, third, From, Times, Sight);
    }

    /// <summary>The same for a tile as the ground counts them.</summary>
    public static Vector2i Source(Vector2i tile, Vector2 centre, Vector2i third)
    {
        var middle = centre.Floored();
        return Source(tile - middle, third) + middle;
    }

    /// <summary>A number for a tile by the road that its copies have as well, or none for one that isn't by it.</summary>
    public static int? Number(Vector2i tile, Vector2 centre, Vector2i third)
    {
        var at = tile - centre.Floored();
        if (WGRepeat.Which(at, third, From, Times, Sight) < 0)
            return null;

        var source = Source(at, third);
        return source.X * 8191 + source.Y;
    }

    /// <summary>The copy of a tile in the middle third, by whose clock all three go, or the tile itself if it isn't by the road.</summary>
    public static Vector2i Clock(Vector2i tile, Vector2i third)
    {
        var time = WGRepeat.Which(tile, third, From, 3, Sight);
        return time < 0 ? tile : tile + third * (1 - time);
    }

    /// <summary>How far somebody who has moved so far in one frame was put back, if it was the road that did it.</summary>
    public static Vector2? Turned(Vector2 moved, Vector2i third)
    {
        if (third == Vector2i.Zero)
            return null;

        var step = new Vector2(third.X, third.Y);
        return (moved - step).Length() < Own ? step : (moved + step).Length() < Own ? -step : null;
    }

    /// <summary>A place on the stretch from the middle of the church: so many thirds along it, and tiles off its middle.</summary>
    public static Vector2 At(Vector2i third, float thirds, float off)
    {
        var step = new Vector2(third.X, third.Y);
        var along = Vector2.Normalize(step);
        return along * From + step * thirds + new Vector2(-along.Y, along.X) * off;
    }

    /// <summary>Tiles off the middle of the road, less than 0 to the right of whoever goes out along it.</summary>
    public static float Side(Vector2 at, Vector2i third)
    {
        var along = Vector2.Normalize(new Vector2(third.X, third.Y));
        return Vector2.Dot(at, new Vector2(-along.Y, along.X));
    }

    /// <summary>How far along the stretch a place is, and how far off its middle.</summary>
    public static (float Along, float Off) Where(Vector2 at, Vector2 third, float from)
    {
        var along = Vector2.Normalize(third);
        return (Vector2.Dot(at, along) - from, MathF.Abs(at.X * along.Y - at.Y * along.X));
    }

    /// <summary>Whether a place is by the stretch: between its ends, and no more than so many tiles off its middle.</summary>
    public static bool IsBy(Vector2 at, Vector2i third, float within)
    {
        if (third == Vector2i.Zero)
            return false;

        var step = new Vector2(third.X, third.Y);
        var (along, off) = Where(at, step, From);
        return along > 0f && along < step.Length() * 3f && off < within;
    }

    /// <summary>Whether somebody this far along is still put back if they run on.</summary>
    public static bool Holds(bool was, bool runs, float along, float length)
    {
        // It takes them in its middle, and lets go of whoever has walked out of that or got too far past it.
        return along >= length && along <= length * 2f || was && runs && along >= length - Spare && along <= length * 2f + Spare;
    }

    /// <summary>How many thirds somebody whom it holds is to be moved by as they run: one back, one on, or none.</summary>
    public static int Turn(float along, float length)
    {
        return along > length * 2f ? -1 : along < length ? 1 : 0;
    }
}
