using System.Linq;
using System.Numerics;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>What a walk came to. The later in this list, the sooner it is kept.</summary>
public enum WGWalkEnd : byte
{
    Nothing,
    TookRelic,
    ChangedChapel,
    Died,
}

/// <summary>One place on a walk: how long they stood there, which way they faced, and what they said.</summary>
public sealed class WGKeptStep
{
    public Vector2 At;
    public float Stood;
    public Vector2 Facing = -Vector2.UnitY;
    public string? Said;

    /// <summary>Where they went between the place before and this one, and how many tiles that was.</summary>
    public readonly List<Vector2> By = new();
    public float Leg;
}

/// <summary>The way somebody walked, and the same way walked again at the pace of a procession. Pure, so it can be tested without a round.</summary>
public sealed class WGKeptWalk
{
    /// <summary>Most places that are kept of one walk, tiles between two of them, and the least a walk has to be to be worth walking.</summary>
    public const int Most = 600;
    public const float Apart = 3f, Least = 40f;

    /// <summary>Tiles between two points of the way from one place to the next. A round that comes back to within this of itself is left out.</summary>
    private const float Fine = 0.7f;

    /// <summary>Tiles from one place to the next that nobody walked: they were somewhere else in between.</summary>
    public const float Gap = 14f;

    /// <summary>Seconds of standing that are kept, those that count as kneeling, and the most of them that anybody stands again.</summary>
    public const float Stands = 4f, Kneels = 10f, Longest = 45f;

    /// <summary>Tiles a second, and tiles between two who walk it.</summary>
    public const float Pace = 2.5f, Behind = 1.4f;

    public readonly string Name;
    public readonly List<WGKeptStep> Steps = new();
    public WGWalkEnd End;

    /// <summary>The way from the last place to where they are.</summary>
    private readonly List<Vector2> _by = new();

    /// <summary>Tiles of it so far.</summary>
    public float Length { get; private set; }

    public WGKeptWalk(string name)
    {
        Name = name;
    }

    /// <summary>Notes where they are now. False if this can't be the same walk any more.</summary>
    public bool Note(Vector2 at, Vector2 facing, float seconds)
    {
        if (Steps.Count == 0)
        {
            Steps.Add(new WGKeptStep { At = at, Facing = facing });
            return true;
        }

        var last = Steps[^1];
        var way = (at - last.At).Length();
        if (way > Gap || Steps.Count >= Most)
            return false;

        if (way < Apart)
        {
            last.Stood += seconds;
            last.Facing = facing;
            Go(last.At, at);
            return true;
        }

        Keep(at, facing);
        return true;
    }

    /// <summary>Notes the place where it ends, however near it is to the last one.</summary>
    public void Close(Vector2 at, Vector2 facing)
    {
        if (Steps.Count > 0 && (at - Steps[^1].At).Length() is > Fine and < Gap)
            Keep(at, facing);
    }

    private void Keep(Vector2 at, Vector2 facing)
    {
        var step = new WGKeptStep { At = at, Facing = facing };
        step.By.AddRange(_by);
        _by.Clear();
        var from = Steps[^1].At;
        foreach (var to in step.By.Append(at))
        {
            step.Leg += (to - from).Length();
            from = to;
        }

        Steps.Add(step);
        Length += step.Leg;
    }

    /// <summary>Adds where they are to the way from the last place, less any round they have made since.</summary>
    private void Go(Vector2 from, Vector2 at)
    {
        if ((at - from).Length() < Fine)
        {
            _by.Clear();
            return;
        }

        var back = _by.FindIndex(point => (at - point).Length() < Fine);
        if (back < 0)
            _by.Add(at);
        else
            _by.RemoveRange(back + 1, _by.Count - back - 1);
    }

    /// <summary>Seconds that are stood at a place when it is walked again.</summary>
    public static float Stay(WGKeptStep step) => step.Stood < Stands ? 0f : Math.Min(step.Stood, Longest);

    /// <summary>Seconds that the whole of it takes the one in front.</summary>
    public float Seconds()
    {
        var seconds = Length / Pace;
        foreach (var step in Steps)
        {
            seconds += Stay(step);
        }

        return seconds;
    }

    /// <summary>How far the front walker is after so many seconds, the last stop they passed, and how long they have stood there.</summary>
    public (float Along, int Step, float? Standing) After(double seconds)
    {
        var along = 0f;
        for (var i = 0; i < Steps.Count; i++)
        {
            if (i > 0)
            {
                var leg = Steps[i].Leg;
                if (seconds < leg / Pace)
                    return (along + (float) seconds * Pace, i - 1, null);

                seconds -= leg / Pace;
                along += leg;
            }

            var stay = Stay(Steps[i]);
            if (seconds < stay)
                return (along, i, (float) seconds);

            seconds -= stay;
        }

        return (along, Steps.Count - 1, (float) seconds);
    }

    /// <summary>The place so many tiles along it, and the way it goes there. Before its beginning it goes straight back.</summary>
    public (Vector2 At, Vector2 Way) Place(float along)
    {
        var way = -Vector2.UnitY;
        for (var i = 1; i < Steps.Count; i++)
        {
            var from = Steps[i - 1].At;
            for (var j = 0; j <= Steps[i].By.Count; j++)
            {
                var to = j < Steps[i].By.Count ? Steps[i].By[j] : Steps[i].At;
                var length = (to - from).Length();
                if (length >= 0.01f)
                {
                    way = (to - from) / length;
                    if (along <= length)
                        return (from + way * along, way);

                    along -= length;
                }

                from = to;
            }
        }

        return (Steps[^1].At, way);
    }

    /// <summary>The one of them that is worth walking again: by what it came to, and then by its length.</summary>
    public static WGKeptWalk? Best(IEnumerable<WGKeptWalk> walks)
    {
        WGKeptWalk? best = null;
        foreach (var walk in walks)
        {
            if (walk.Length >= Least && (best == null || (walk.End, walk.Length).CompareTo((best.End, best.Length)) > 0))
                best = walk;
        }

        return best;
    }
}
