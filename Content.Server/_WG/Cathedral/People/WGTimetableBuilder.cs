using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Draws the timetable for a plan: three files, people alone and in twos, and the kept lines. Takes half a second, so it runs off the main thread.</summary>
public sealed partial class WGTimetableBuilder
{
    /// <summary>Lines drawn to choose from, and how many are chosen: every fourth of them is walked by two.</summary>
    private const int Drawn = 1400, Chosen = 80, PairEvery = 4;

    /// <summary>Lines nobody walks.</summary>
    private const int KeptLines = 24;

    /// <summary>Pairs in a file, the tiles between two of them, and how many go before a gap.</summary>
    public const int FilePairs = 8, FileGap = 4;
    public const float FileSpacing = 1.6f, FileSide = 0.7f;

    /// <summary>Of two who walk together one is half a step behind, or they would stand on one spot where the way turns about.</summary>
    private const float PairBehind = 0.8f;

    /// <summary>Seconds a file kneels at its chapel.</summary>
    private const float FileKneels = 40f;

    /// <summary>Tiles short of the world's radius where somebody steps over the edge, just before the sweep would take them.</summary>
    public const float EdgeAt = 8.5f;

    /// <summary>The longest stay on the way, and the longest at home.</summary>
    private const float LongestStop = 90f, LongestHome = 150f;

    /// <summary>Seconds between two moments at which it is asked who is in sight of where.</summary>
    private const int SightStep = 4;

    private const int SightSteps = (int) (WGTimetableLine.Moving / SightStep);

    private readonly WGCathedralPlan _plan;
    private readonly Random _random;
    private readonly float _edge;

    private WGTimetableBuilder(WGCathedralPlan plan, int seed)
    {
        _plan = plan;
        _random = new Random(seed);
        _edge = plan.Radius - EdgeAt;
    }

    /// <summary>The timetable of a plan. The same seed gives the same one.</summary>
    public static WGCathedralTimetable Build(WGCathedralPlan plan, int seed)
    {
        return new WGTimetableBuilder(plan, seed).Run();
    }

    private WGCathedralTimetable Run()
    {
        LayBoard();
        DrawWays();

        var all = Draw();
        var drawn = all.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Where(Keeps).ToList();
        var spots = Spots();
        var seen = drawn.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(line => Sight(line, spots)).ToArray();
        var chosen = Choose(seen, all.Count * Chosen / Drawn);
        var taken = chosen.ToHashSet();

        var lines = new List<WGTimetableLine>();
        for (var i = 0; i < chosen.Count; i++)
        {
            var line = drawn[chosen[i]];
            if (i % PairEvery != PairEvery - 1)
            {
                lines.Add(Beside(line, lines.Count, 1.1f + _random.NextSingle() * 0.5f));
                continue;
            }

            lines.Add(Beside(line, lines.Count, 1.7f));
            lines.Add(Beside(line, lines.Count, 0.7f, PairBehind));
        }

        var meets = Meets(lines);
        var files = lines.Count;
        var gaps = new List<WGTimetableLine>();
        for (var file = 0; file < _plan.Roads.Length / 2; file++)
        {
            var lead = File(file);
            for (var gap = 1; gap <= FilePairs / FileGap; gap++)
            {
                gaps.Add(lead.For(gaps.Count, 0f, FileSpacing * (FileGap * gap + gap - 1)));
            }

            for (var n = 0; n < FilePairs * 2; n++)
            {
                var rank = n / 2;
                lines.Add(lead.For(lines.Count, n % 2 == 0 ? FileSide : -FileSide, FileSpacing * (rank + rank / FileGap)));
            }
        }

        var beadles = lines.Count;
        Patrols(lines);
        Hounds(lines);
        var kept = Keep(Enumerable.Range(0, drawn.Count).Where(i => !taken.Contains(i)).Select(i => drawn[i]).ToList());
        return new WGCathedralTimetable
        {
            Lines = lines.Concat(kept.Select((line, i) => line.For(lines.Count + i, line.Side, line.Behind))).ToArray(),
            Files = files,
            Beadles = beadles,
            Kept = kept,
            Gaps = gaps.ToArray(),
            Meets = meets,
            Greets = Greets(lines.GetRange(0, files), kept, meets),
        };
    }

    /// <summary>Tiles by which a line has to miss whatever is in the way.</summary>
    private const float Graze = 0.1f;

    /// <summary>Whether a line, corners cut and all, never steps on anything that is in the way.</summary>
    private bool Keeps(WGTimetableLine line)
    {
        for (var t = 0.0; t < WGTimetableLine.Moving; t += 0.2)
        {
            var at = line.WhereWalked(t).At;
            if (!Indoors(at) && !(Open(at + new Vector2(Graze, Graze)) && Open(at - new Vector2(Graze, Graze)) && Open(at + new Vector2(Graze, -Graze)) && Open(at + new Vector2(-Graze, Graze))))
                return false;
        }

        return true;
    }

    private bool Indoors(Vector2 at)
    {
        return at.X >= _plan.Church.Left && at.X < _plan.Church.Right && at.Y >= _plan.Church.Bottom && at.Y < _plan.Church.Top;
    }

    /// <summary>Somebody's own line along a way: a little to the left of it, or less where that is in the way.</summary>
    private WGTimetableLine Beside(WGTimetableLine line, int seed, float side, float behind = 0f, bool kept = false)
    {
        var own = line.For(seed, side, behind, kept);
        for (var i = 0; i < 3 && !Keeps(own); i++)
        {
            side = i == 2 ? 0f : side * 0.5f;
            own = line.For(seed, side, behind, kept);
        }

        return own;
    }

    /// <summary>A file's way: in by one road, a while at its chapel and in the nave, and out by the road opposite.</summary>
    private WGTimetableLine File(int file)
    {
        var count = _plan.Roads.Length;
        var road = file * 2 % count;
        var into = _plan.Roads[road];
        var away = _plan.Roads[(road + count / 2) % count];
        var way = new List<WGWayPoint> { new(Vector2.Normalize(into.Line[^1]) * _edge, FileSide) };

        for (var i = into.Walked.Length - 1; i > 0; i--)
        {
            if ((into.Walked.Length - 1 - i) % 3 == 0 || Turns(into.Walked, i))
                way.Add(new WGWayPoint(into.Walked[i], FileSide));
        }

        var door = Turned(ChapelDoor, _plan.Chapels[road]);
        var kneel = Enumerable.Range(0, way.Count).MinBy(i => (way[i].At - door).LengthSquared());

        // The great door is to the south, and the shorter way there from one road is on the way to the road opposite.
        Arc(way, into.Bearing, -MathF.PI / 2f);
        // One file goes round by the east of the church, the next by the west.
        var hand = file % 2 == 0 ? 1f : -1f;
        var pews = way.Count + Array.IndexOf(Nave, NaveHead);
        foreach (var at in Nave)
        {
            way.Add(new WGWayPoint(at with { X = at.X * hand }, at.Y < -47f ? FileSide : NaveRoom(at)));
        }

        Arc(way, -MathF.PI / 2f, away.Bearing);
        for (var i = 1; i < away.Walked.Length; i++)
        {
            if (i % 3 == 1 || Turns(away.Walked, i))
                way.Add(new WGWayPoint(away.Walked[i], FileSide));
        }

        way.Add(new WGWayPoint(away.Line[^1], FileSide));
        way.Add(new WGWayPoint(Vector2.Normalize(away.Line[^1]) * _edge, FileSide));

        var along = WGTimetableLine.Measure(way);
        var rest = (float) WGTimetableLine.Moving - along[^1] / WGTimetableLine.Pace - FileKneels;
        var stops = new[] { new WGWayStop(along[kneel], FileKneels, WGDoing.Kneel), new WGWayStop(along[pews], rest, WGDoing.Kneel, Vector2.UnitY) };
        // It steps in off the edge as the stroke ends on which the hand lay over its road.
        var enters = (file * 2 % WGCathedralBreath.Round + 1) * WGCathedralBreath.Stroke;
        var offset = (float) ((WGTimetableLine.Moving - enters) % WGTimetableLine.Moving);
        return new WGTimetableLine(0, way.ToArray(), stops, offset, file: file);
    }

    /// <summary>Where the head of a file kneels: at the end of the rail, with the rest in two rows beside it and up the aisle.</summary>
    private static readonly Vector2 NaveHead = new(7.6f, -0.4f);

    /// <summary>How far to either side of the way through the church there is room: least in the porch and down a side aisle.</summary>
    private static float NaveRoom(Vector2 at) => at.X > 7.5f ? 0.2f : at.Y < -31f ? 0.35f : 0.6f;

    private static readonly Vector2[] Nave =
    {
        new(0f, -52f), new(0f, -41f), new(-1.8f, -39.5f), new(-1.8f, -37f), new(-0.6f, -35f), new(0f, -32f), new(0f, -20f), new(0f, -2f),
        new(1f, -0.4f), new(6.4f, -0.4f), NaveHead, new(8f, -1.5f), new(8f, -20f), new(8f, -31f), new(5f, -32.3f), new(4.5f, -34f), new(4.5f, -36.5f),
        new(1.8f, -39.5f), new(0f, -41.5f), new(0f, -52f),
    };

    /// <summary>Whether a way turns so much at a point that whoever leaves the point out cuts a corner. Of the rest every third is enough.</summary>
    private static bool Turns(Vector2[] way, int i)
    {
        return i > 0 && i < way.Length - 1 && Vector2.Dot(Vector2.Normalize(way[i] - way[i - 1]), Vector2.Normalize(way[i + 1] - way[i])) < 0.998f;
    }

    /// <summary>Along the ring from one bearing to another, the shorter way.</summary>
    private static void Arc(List<WGWayPoint> way, float from, float to)
    {
        var turn = (float) Math.IEEERemainder(to - from, MathF.Tau);
        var steps = Math.Max(1, (int) MathF.Ceiling(MathF.Abs(turn) * WGCathedralPlanner.RingRadius / 3f));
        for (var i = 0; i <= steps; i++)
        {
            way.Add(new WGWayPoint(WGCathedralPlanner.Way(from + turn * i / steps) * WGCathedralPlanner.RingRadius, FileSide));
        }
    }

    /// <summary>Draws lines: from home to one, two or three places and home again, with the rest of the turn shared out among the stays.</summary>
    private List<WGTimetableLine> Draw()
    {
        var lines = new List<WGTimetableLine>();
        var homes = _places.Where(place => place.Home).ToArray();
        var places = _places.Where(place => !place.Home && !place.Lamp).ToArray();
        var lamps = _places.Where(place => place.Lamp).ToArray();
        if (homes.Length == 0)
            homes = places;
        if (homes.Length == 0 || lamps.Length == 0)
            return lines;

        // A small world has shorter ways, so more of the turn is spent at them.
        var full = _plan.Roads.Length > 2;
        var wanted = full ? Drawn : Drawn / 4;
        for (var tries = 0; lines.Count < wanted && tries < wanted * 40; tries++)
        {
            var home = homes[_random.Next(homes.Length)];
            var calls = new List<Place> { home };
            for (var n = full ? _random.Next(1, 4) : _random.Next(2, 5); n > 0; n--)
            {
                var next = places.Length > 0 && _random.NextSingle() < 0.45f ? places[_random.Next(places.Length)] : lamps[_random.Next(lamps.Length)];
                if (next.Node != calls[^1].Node)
                    calls.Add(next);
            }

            if (calls[^1].Node != home.Node)
                calls.Add(home);
            if (calls.Count >= 3 && TryLine(calls, full, out var line))
                lines.Add(line);
        }

        return lines;
    }

    private bool TryLine(List<Place> calls, bool full, out WGTimetableLine line)
    {
        line = default!;
        var length = 0f;
        for (var i = 1; i < calls.Count; i++)
        {
            length += Distance(calls[i - 1].Node, calls[i].Node);
        }

        var moving = (float) WGTimetableLine.Moving;
        if (length > 950f || full && length < 500f)
            return false;

        // Each stay takes its share of what the walking leaves, the one at home the most.
        var stays = calls.Count - 1;
        var shares = new float[stays];
        for (var i = 0; i < stays; i++)
        {
            shares[i] = (0.5f + _random.NextSingle()) * (i == stays - 1 ? 1.6f : 1f);
        }

        var rest = moving - length / WGTimetableLine.Pace;
        var sum = shares.Sum();
        for (var i = 0; i < stays; i++)
        {
            shares[i] *= rest / sum;
            if (shares[i] > (i == stays - 1 ? LongestHome : LongestStop) * (full ? 1f : 1.5f))
                return false;
        }

        var way = new List<WGWayPoint>();
        var ends = new int[stays];
        for (var i = 0; i < stays; i++)
        {
            Route(calls[i].Node, calls[i + 1].Node, way);
            ends[i] = way.Count - 1;
        }

        Narrow(way);
        var along = WGTimetableLine.Measure(way);
        // Measured along the way itself, which is what is walked.
        shares[^1] += moving - along[^1] / WGTimetableLine.Pace - shares.Sum();
        if (shares[^1] < 5f)
            return false;

        var stops = new WGWayStop[stays];
        for (var i = 0; i < stays; i++)
        {
            stops[i] = new WGWayStop(along[ends[i]], shares[i], calls[i + 1].Doing, calls[i + 1].Faces);
        }

        line = new WGTimetableLine(0, way.ToArray(), stops, _random.NextSingle() * moving);
        return true;
    }

    /// <summary>A place every ten tiles of every road.</summary>
    private List<Vector2> Spots()
    {
        var spots = new List<Vector2>();
        foreach (var road in _plan.Roads)
        {
            for (var i = 5; i < road.Walked.Length; i += 10)
            {
                spots.Add(road.Walked[i]);
            }
        }

        return spots;
    }

    /// <summary>A bit for every spot and moment: whether a line's walker is on the screen of someone who stands there then.</summary>
    private static ulong[] Sight(WGTimetableLine line, List<Vector2> spots)
    {
        var bits = new ulong[(spots.Count * SightSteps + 63) / 64];
        for (var t = 0; t < SightSteps; t++)
        {
            var at = line.WhereWalked(t * SightStep).At;
            for (var i = 0; i < spots.Count; i++)
            {
                var off = Vector2.Abs(spots[i] - at);
                if (off.X >= 10f || off.Y >= 7f)
                    continue;

                var bit = i * SightSteps + t;
                bits[bit >> 6] |= 1ul << (bit & 63);
            }
        }

        return bits;
    }

    /// <summary>The lines that together leave the least road empty, one at a time and the best first.</summary>
    private static List<int> Choose(ulong[][] seen, int count)
    {
        var chosen = new List<int>();
        if (seen.Length == 0)
            return chosen;

        var got = new ulong[seen[0].Length];
        var left = Enumerable.Range(0, seen.Length).ToList();
        while (chosen.Count < count && left.Count > 0)
        {
            var best = left.MaxBy(i =>
            {
                var gain = 0;
                for (var w = 0; w < got.Length; w++)
                {
                    gain += BitOperations.PopCount(seen[i][w] & ~got[w]);
                }

                return gain;
            });

            for (var w = 0; w < got.Length; w++)
            {
                got[w] |= seen[best][w];
            }

            chosen.Add(best);
            left.Remove(best);
        }

        return chosen;
    }

    /// <summary>The lines nobody walks, chosen so that in every breath as many landing fields as can be have one go by on the road nearest to them.</summary>
    private WGTimetableLine[] Keep(List<WGTimetableLine> lines)
    {
        var fields = _plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Landing)
            .Select(site => _plan.Roads.SelectMany(road => road.Walked).MinBy(p => (p - new Vector2(site.Heart.X, site.Heart.Y)).LengthSquared()))
            .ToArray();
        var stroke = (int) WGCathedralBreath.Stroke;
        var passes = lines.Select(line =>
        {
            var set = new HashSet<int>();
            for (var t = 0; t < WGTimetableLine.Moving; t += 2)
            {
                var at = line.WhereWalked(t).At;
                for (var i = 0; i < fields.Length; i++)
                {
                    if ((at - fields[i]).LengthSquared() < 100f)
                        set.Add(i * WGCathedralBreath.Round + t / stroke);
                }
            }

            return set;
        }).ToArray();

        var kept = new List<WGTimetableLine>();
        var left = Enumerable.Range(0, lines.Count).ToList();
        var got = new HashSet<int>();
        while (kept.Count < KeptLines && left.Count > 0)
        {
            var best = left.MaxBy(i => passes[i].Count(pass => !got.Contains(pass)));
            // Every field has one in every breath: begin again, so that no two visitors need share one.
            if (passes[best].All(got.Contains) && got.Count > 0)
            {
                got.Clear();
                best = left.MaxBy(i => passes[i].Count);
            }

            got.UnionWith(passes[best]);
            kept.Add(Beside(lines[best], kept.Count, 1.3f, kept: true));
            left.Remove(best);
        }

        return kept.ToArray();
    }

    /// <summary>Seconds of walking between two moments at which it is asked who passes whom, and for which somebody who has called says nothing more.</summary>
    private const double MeetStep = 0.5, Quiet = 25;

    /// <summary>Tiles from which two of them speak to each other, and how nearly face to face they have to be.</summary>
    private const float Speaks = 3.5f, Facing = -0.7f;

    /// <summary>Whether somebody comes up to somebody else, face to face and close by.</summary>
    private static bool Passes(WGTimetablePlace one, WGTimetablePlace other)
    {
        var off = other.At - one.At;
        return off.LengthSquared() <= Speaks * Speaks && other.Doing == WGDoing.Walk && Vector2.Dot(one.Facing, other.Facing) <= Facing && Vector2.Dot(off, one.Facing) >= 0f;
    }

    /// <summary>Who passes one of the lines that nobody walks, and when, those left out who have something to say to somebody else just then.</summary>
    private static WGTimetableMeet[] Greets(List<WGTimetableLine> lines, WGTimetableLine[] kept, WGTimetableMeet[] meets)
    {
        const double apart = 8;
        var greets = new List<WGTimetableMeet>();
        var speaks = Enumerable.Range(0, lines.Count).Select(_ => new List<double>()).ToArray();
        foreach (var meet in meets)
        {
            speaks[meet.Caller].Add(meet.At);
            speaks[meet.Answerer].Add(meet.At);
        }

        var greeted = new double[kept.Length];
        Array.Fill(greeted, -Quiet);
        var places = new WGTimetablePlace[lines.Count];
        for (var t = 0.0; t < WGTimetableLine.Moving; t += MeetStep)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                places[i] = lines[i].WhereWalked(t);
            }

            for (var k = 0; k < kept.Length; k++)
            {
                var place = kept[k].WhereWalked(t);
                if (place.Doing != WGDoing.Walk || t - greeted[k] < Quiet)
                    continue;

                for (var i = 0; i < lines.Count; i++)
                {
                    if (places[i].Doing != WGDoing.Walk || !Passes(places[i], place) || speaks[i].Exists(at => Math.Abs(at - t) < apart))
                        continue;

                    greets.Add(new WGTimetableMeet(t, i, k));
                    speaks[i].Add(t);
                    greeted[k] = t;
                    break;
                }
            }
        }

        return greets.ToArray();
    }

    /// <summary>Who passes whom, face to face and close by, and when.</summary>
    private static WGTimetableMeet[] Meets(List<WGTimetableLine> lines)
    {
        var meets = new List<WGTimetableMeet>();
        var spoke = new double[lines.Count];
        Array.Fill(spoke, -Quiet);
        var places = new WGTimetablePlace[lines.Count];
        for (var t = 0.0; t < WGTimetableLine.Moving; t += MeetStep)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                places[i] = lines[i].WhereWalked(t);
            }

            for (var a = 0; a < lines.Count; a++)
            {
                if (places[a].Doing != WGDoing.Walk || t - spoke[a] < Quiet)
                    continue;

                for (var b = a + 1; b < lines.Count; b++)
                {
                    if (t - spoke[b] < Quiet || !Passes(places[a], places[b]))
                        continue;

                    meets.Add(new WGTimetableMeet(t, a, b));
                    spoke[a] = spoke[b] = t;
                    break;
                }
            }
        }

        return meets.ToArray();
    }
}
