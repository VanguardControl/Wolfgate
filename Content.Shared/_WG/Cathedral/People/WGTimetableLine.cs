using System.Numerics;
using Content.Shared._WG.Cathedral.Laws;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>What somebody in the timetable is doing at a moment.</summary>
[Serializable, NetSerializable]
public enum WGDoing : byte
{
    Walk,
    Stand,
    Kneel,

    /// <summary>Indoors, with the door shut behind them.</summary>
    Home,
}

/// <summary>A point somebody walks through, from the middle of the church, and how far to either side of it there is room.</summary>
[Serializable, NetSerializable]
public readonly record struct WGWayPoint(Vector2 At, float Room);

/// <summary>A stay on the way: how far along it, how long, what is done there, and which way everyone faces, if not the way they go.</summary>
[Serializable, NetSerializable]
public readonly record struct WGWayStop(float Along, float Seconds, WGDoing Doing, Vector2? Facing = null);

/// <summary>Where somebody in the timetable is, from the middle of the church, and what they are doing. They hurry where they go round something and nobody could keep up at a walk.</summary>
public readonly record struct WGTimetablePlace(Vector2 At, Vector2 Facing, WGDoing Doing, float Along, bool Hurries = false);

/// <summary>One line of the timetable: a loop that takes one turn of the hand. The time alone gives the place, so nothing is networked.</summary>
public sealed class WGTimetableLine
{
    /// <summary>Tiles a second.</summary>
    public const float Pace = 2.5f;

    /// <summary>Seconds in one turn of the hand, and those of them that aren't a stroke, when nobody moves.</summary>
    public const double Turn = WGCathedralBreath.Round * WGCathedralBreath.Length, Moving = WGCathedralBreath.Round * WGCathedralBreath.Stroke;

    /// <summary>Tiles to either side of a point that its direction is taken over, which rounds the corners.</summary>
    public const float Round = 1.6f;

    /// <summary>Tiles between two points of a way that nobody walks: the step over the edge of the world.</summary>
    private const float Step = 60f;

    /// <summary>How much longer a leg is than it is said to be where they hurry.</summary>
    private const float Haste = 1.02f;

    private readonly WGWayPoint[] _way;
    private readonly float[] _along;
    private readonly WGWayStop[] _stops;

    /// <summary>It ends on the spot where it began, and not across the world.</summary>
    private readonly bool _closed;

    /// <summary>Who walks it: the same person from round to round, on new roads.</summary>
    public readonly int Seed;

    /// <summary>Seconds of the turn, strokes left out, that this line is ahead of the turn's beginning.</summary>
    public readonly float Offset;

    /// <summary>Tiles behind the one who leads, and to the right of the middle of the way.</summary>
    public readonly float Behind, Side;

    /// <summary>The file it belongs to, or -1.</summary>
    public readonly int File;

    /// <summary>Nobody walks this one. It is kept for a visitor.</summary>
    public readonly bool Kept;

    /// <summary>The length of the way in tiles; the step over the edge counts for none.</summary>
    public float Length => _along[^1];

    public IReadOnlyList<WGWayPoint> Way => _way;
    public IReadOnlyList<WGWayStop> Stops => _stops;

    /// <summary>How far along each point of the way is.</summary>
    public IReadOnlyList<float> Distances => _along;

    public WGTimetableLine(int seed, WGWayPoint[] way, WGWayStop[] stops, float offset, float side = 0f, float behind = 0f, int file = -1, bool kept = false, float[]? along = null)
    {
        Seed = seed;
        Offset = offset;
        Side = side;
        Behind = behind;
        File = file;
        Kept = kept;
        _way = way;
        _stops = stops;
        _along = along ?? Measure(way);
        _closed = (way[0].At - way[^1].At).LengthSquared() < 0.01f;
    }

    /// <summary>The same times on another way. Its points are as far along as they are said to be, however far apart they lie.</summary>
    public WGTimetableLine By(WGWayPoint[] way, float[] along, WGWayStop[] stops) => new(Seed, way, stops, Offset, Side, Behind, File, Kept, along);

    /// <summary>The same way at the same times, for somebody else.</summary>
    public WGTimetableLine For(int seed, float side, float behind = 0f, bool kept = false)
    {
        return new WGTimetableLine(seed, _way, _stops, Offset, side, behind, File, kept, _along);
    }

    /// <summary>How far along each point of a way is.</summary>
    public static float[] Measure(IReadOnlyList<WGWayPoint> way)
    {
        var along = new float[way.Count];
        for (var i = 1; i < way.Count; i++)
        {
            var leg = (way[i].At - way[i - 1].At).Length();
            along[i] = along[i - 1] + (leg > Step ? 0f : leg);
        }

        return along;
    }

    /// <summary>Seconds of the turn gone by at a time, strokes left out.</summary>
    public static double Walked(TimeSpan now)
    {
        var walked = WGCathedralBreath.Count(now) % WGCathedralBreath.Round * WGCathedralBreath.Stroke
                     + Math.Min(WGCathedralBreath.At(now), WGCathedralBreath.Stroke);
        return walked < 0 ? walked + Moving : walked;
    }

    /// <summary>Where the walker is at a time. They stand still on the stroke.</summary>
    public WGTimetablePlace Where(TimeSpan now)
    {
        return WhereWalked(Walked(now));
    }

    /// <summary>Where the walker is so many seconds into the turn, strokes left out.</summary>
    public WGTimetablePlace WhereWalked(double walked)
    {
        var left = (float) ((walked + Offset) % Moving);
        var doing = WGDoing.Walk;
        var along = 0f;
        Vector2? facing = null;
        foreach (var stop in _stops)
        {
            var walk = (stop.Along - along) / Pace;
            if (left < walk)
                break;

            left -= walk;
            along = stop.Along;
            if (left < stop.Seconds)
            {
                doing = stop.Doing;
                facing = stop.Facing;
                left = 0f;
                break;
            }

            left -= stop.Seconds;
        }

        along += left * Pace - Behind;
        if (along < 0f)
            along += Length;

        var place = At(Math.Min(along, Length), doing);
        return facing is { } way ? place with { Facing = way } : place;
    }

    private WGTimetablePlace At(float along, WGDoing doing)
    {
        // Of points that lie at one distance, the last: past the step over the edge.
        var leg = 0;
        var above = _along.Length;
        while (above - leg > 1)
        {
            var middle = (leg + above) / 2;
            if (_along[middle] <= along)
                leg = middle;
            else
                above = middle;
        }

        leg = Math.Min(leg, _way.Length - 2);
        var (here, room) = Between(leg, along);
        var ahead = Along(leg, along + Round, 1);
        var back = Along(leg, along - Round, -1);
        // At a point where somebody turns about, this shrinks to nothing and grows again, and nobody jumps across.
        var way = (ahead - back) / (Round * 2f);
        // Longer than that where they go round something, and nobody steps further aside for it.
        if (way.LengthSquared() > 1f)
            way = Vector2.Normalize(way);
        var side = Math.Clamp(Side, -room, room);
        var facing = way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : Direction(leg);
        var hurries = !IsStep(leg) && (_way[leg + 1].At - _way[leg].At).Length() > (_along[leg + 1] - _along[leg]) * Haste + 0.001f;
        return new WGTimetablePlace(here + new Vector2(way.Y, -way.X) * side, facing, doing, along, hurries);
    }

    /// <summary>A point so far along, going no further than the step over the edge on either side.</summary>
    private Vector2 Along(int leg, float along, int step)
    {
        if (_closed && along < 0f)
        {
            along += Length;
            leg = _way.Length - 2;
        }
        else if (_closed && along > Length)
        {
            along -= Length;
            leg = 0;
        }

        while (step > 0 && leg + 1 < _way.Length - 1 && _along[leg + 1] < along && !IsStep(leg + 1))
            leg++;
        while (step < 0 && leg > 0 && _along[leg] > along && !IsStep(leg - 1))
            leg--;

        // Past the end of what is walked, on in the same line.
        var length = _along[leg + 1] - _along[leg];
        if (length <= 0f)
            return _way[leg].At;

        var part = (along - _along[leg]) / length;
        return _way[leg].At + (_way[leg + 1].At - _way[leg].At) * part;
    }

    /// <summary>Whether nobody walks from a point of the way to the next: it is the step over the edge of the world.</summary>
    public bool IsStep(int leg)
    {
        return (_way[leg + 1].At - _way[leg].At).LengthSquared() > Step * Step;
    }

    private (Vector2, float) Between(int leg, float along)
    {
        var length = _along[leg + 1] - _along[leg];
        var part = length <= 0f ? 1f : Math.Clamp((along - _along[leg]) / length, 0f, 1f);
        var (from, to) = (_way[leg], _way[leg + 1]);
        return (from.At + (to.At - from.At) * part, from.Room + (to.Room - from.Room) * part);
    }

    private Vector2 Direction(int leg)
    {
        for (; leg >= 0; leg--)
        {
            var way = _way[leg + 1].At - _way[leg].At;
            if (way.LengthSquared() is > 0.0001f and < Step * Step)
                return Vector2.Normalize(way);
        }

        return -Vector2.UnitY;
    }
}
