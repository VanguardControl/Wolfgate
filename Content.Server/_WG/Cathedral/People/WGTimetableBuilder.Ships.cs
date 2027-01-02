using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Strange;

namespace Content.Server._WG.Cathedral.People;

/// <summary>A ship on the ground: her box as she measures it, and the turn to that from a place on the ground, which counts from the middle of the church.</summary>
public readonly record struct WGGroundedShip(Matrix3x2 Turn, Box2 Box)
{
    /// <summary>Tiles by which a ship can stir and still lie where she did.</summary>
    private const float Stirs = 0.3f;

    /// <summary>Whether a place is inside her, or within so many tiles of her.</summary>
    public bool Holds(Vector2 at, float within = 0f) => Box.Enlarged(within).Contains(Vector2.Transform(at, Turn));

    /// <summary>Whether she lies as she did before.</summary>
    public bool LiesAs(WGGroundedShip before)
    {
        if (!Matrix3x2.Invert(Turn, out var now) || !Matrix3x2.Invert(before.Turn, out var then))
            return false;

        var (here, there) = (Vector2.Transform(Box.BottomLeft, now) - Vector2.Transform(before.Box.BottomLeft, then), Vector2.Transform(Box.TopRight, now) - Vector2.Transform(before.Box.TopRight, then));
        return here.LengthSquared() < Stirs * Stirs && there.LengthSquared() < Stirs * Stirs;
    }
}

/// <summary>Takes lines round the ships that lie on them. Everybody is where they would have been as soon as they are past her, so nobody comes late to anything.</summary>
public sealed partial class WGTimetableBuilder
{
    /// <summary>Tiles from a ship to the middle of a way round her: with room for two beside each other, and where there is none, for one.</summary>
    private const float ByAShip = 2.3f, CloseByAShip = 1f;

    /// <summary>How much longer a way round may be than what it stands in for. They walk it faster by as much.</summary>
    private const float Longest = 1.3f;

    /// <summary>How much slower they may go where it is shorter, as where it cuts a corner. Rather than creep they wait before the ship first.</summary>
    private const float Slowest = 0.65f;

    /// <summary>What it costs to cross ground that somebody walks on anyway, any other, and what the Convoy may stand on; and how much more where two can't walk beside each other.</summary>
    private const byte Trodden = 10, Wild = 12, Shunned = 40, Narrows = 15;

    /// <summary>Tiles to either side of a way that two who walk beside each other take up.</summary>
    private const float ForTwo = 1.3f;

    /// <summary>Tiles that are looked at for a way round, at the most.</summary>
    private const int Looks = 60000;

    /// <summary>Tiles from open ground at which a way round can join a point that isn't on it.</summary>
    private const float Joins = 3f;

    /// <summary>What a way round can cross of the church: the ground before its front, and its door.</summary>
    private static readonly Box2i Forecourt = new(-30, -48, 31, -44), GreatDoor = new(-1, -44, 2, -40);

    /// <summary>Tiles before and behind a ship at which a line leaves its way. The first that is far enough is taken.</summary>
    private static readonly float[] Leaves = { 10f, 20f, 34f, 50f, 70f, 100f };

    /// <summary>Of the tiles that are left to a ship: nobody could walk there without her either, or they could.</summary>
    private const byte Shut = 1, Berth = 2;

    /// <summary>Which of those each tile is, or 0.</summary>
    private byte[] _under = Array.Empty<byte>();

    /// <summary>What is left to the ships is wide enough for whoever walks beside somebody.</summary>
    private bool _wide;

    /// <summary>What it costs to come to each tile, and from which.</summary>
    private int[] _spent = Array.Empty<int>(), _before = Array.Empty<int>();

    private readonly Dictionary<(Vector2i From, Vector2i To), Vector2[]?> _rounds = new();

    /// <summary>
    /// A table with its lines taken round these ships, and round whatever else is said to stand on the ash. A line that no
    /// ship lies on stays as it is, and so does one for which there is no way.
    /// </summary>
    public static WGCathedralTimetable Round(WGCathedralPlan plan, WGCathedralTimetable table, IReadOnlyCollection<WGGroundedShip> ships, Func<Vector2i, bool>? stands = null)
    {
        var round = table.Lines.Concat(table.Gaps).Concat(table.Kept).ToArray();
        foreach (var by in new[] { ByAShip, CloseByAShip })
        {
            var builder = new WGTimetableBuilder(plan, 0) { _wide = by == ByAShip };
            builder.LayGround(ships, by, stands);
            // A file and a squad have one way between them.
            var ways = new Dictionary<IReadOnlyList<WGWayPoint>, (WGWayPoint[] Way, float[] Along, WGWayStop[] Stops)?>(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < round.Length; i++)
            {
                if (!ways.TryGetValue(round[i].Way, out var other))
                    ways[round[i].Way] = other = builder.Round(round[i]);
                if (other is { } way)
                    round[i] = round[i].By(way.Way, way.Along, way.Stops);
            }
        }

        var (gaps, kept) = (table.Lines.Length, table.Lines.Length + table.Gaps.Length);
        return table with { Lines = round[..gaps], Gaps = round[gaps..kept], Kept = round[kept..] };
    }

    /// <summary>The board of everything that can be walked on with nobody's way over it: the ash too, and the graves beside the roads.</summary>
    private void LayGround(IReadOnlyCollection<WGGroundedShip> ships, float by, Func<Vector2i, bool>? stands)
    {
        LayBoard();
        _under = new byte[_board.Length];
        _spent = new int[_board.Length];
        _before = new int[_board.Length];
        for (var i = 0; i < _board.Length; i++)
        {
            var tile = TileAt(i);
            _board[i] = Point(tile).LengthSquared() < _edge * _edge && stands?.Invoke(tile) != true ? Wild : (byte) 0;
        }

        foreach (var (tile, cell) in _plan.Cells)
        {
            if (cell is not (WGCathedralCell.Grave or WGCathedralCell.Track or WGCathedralCell.Rut))
                this[tile] = Cost(cell) > 0 && !Repeats(tile) ? Trodden : (byte) 0;
        }

        BarLongRoad();

        // The plan says nothing of what is under these.
        Fill(_plan.Church, _ => 0);
        foreach (var chapel in _plan.Chapels)
        {
            const int half = WGCathedralPlanner.ChapelSize / 2;
            Fill(new Box2i(chapel.Centre - new Vector2i(half, half), chapel.Centre + new Vector2i(half + 1, half + 1)), _ => 0);
        }

        Fill(Forecourt, _ => Trodden);
        Fill(GreatDoor, _ => Trodden);
        foreach (var fitting in _plan.Fittings)
        {
            this[fitting.Tile] = 0;
        }

        // The Convoy may be at any of its stops, but its loop goes round the whole world, and somebody may have to cross it.
        foreach (var stop in _plan.Convoy)
        {
            Fill(WGCathedralPlanner.Room(stop), was => was > 0 ? Shunned : (byte) 0);
        }

        foreach (var ship in ships)
        {
            if (!Matrix3x2.Invert(ship.Turn, out var back))
                continue;

            var bounds = back.TransformBox(ship.Box.Enlarged(by));
            for (var x = Math.Max(-_reach, (int) MathF.Floor(bounds.Left)); x <= Math.Min(_reach, (int) MathF.Ceiling(bounds.Right)); x++)
            for (var y = Math.Max(-_reach, (int) MathF.Floor(bounds.Bottom)); y <= Math.Min(_reach, (int) MathF.Ceiling(bounds.Top)); y++)
            {
                var tile = new Vector2i(x, y);
                if (!ship.Holds(Point(tile), by))
                    continue;

                ref var under = ref _under[Index(tile)];
                under = Math.Max(under, this[tile] > 0 ? Berth : Shut);
                this[tile] = 0;
            }
        }
    }

    /// <summary>Closes the ash in sight of the road that repeats. Whoever goes round a ship on the footpath stays behind the hedge.</summary>
    private void BarLongRoad()
    {
        if (_plan.LongRoad is not { } road)
            return;

        const float sight = WGLongRoad.Sight + 1f;
        var hedged = MathF.Sign(WGLongRoad.Side(_plan.Roads[road.Road].Walked.First(at => WGLongRoad.IsBy(at, road.Third, sight)), road.Third));
        var corners = new[] { WGLongRoad.At(road.Third, 0f, sight), WGLongRoad.At(road.Third, 0f, -sight), WGLongRoad.At(road.Third, 3f, sight), WGLongRoad.At(road.Third, 3f, -sight) };
        var (least, most) = (Tile(corners.Aggregate(Vector2.Min)), Tile(corners.Aggregate(Vector2.Max)));
        for (var x = least.X; x <= most.X; x++)
        for (var y = least.Y; y <= most.Y; y++)
        {
            var at = new Vector2(x, y);
            if (WGLongRoad.IsBy(at, road.Third, sight) && WGLongRoad.Side(at, road.Third) * hedged < WGCathedralPlanner.HedgeOff)
                this[new Vector2i(x, y)] = 0;
        }
    }

    /// <summary>Gives every tile in a box another cost, by the one it had.</summary>
    private void Fill(Box2i box, Func<byte, byte> cost)
    {
        for (var x = box.Left; x < box.Right; x++)
        for (var y = box.Bottom; y < box.Top; y++)
        {
            var tile = new Vector2i(x, y);
            this[tile] = cost(this[tile]);
        }
    }

    /// <summary>A line's way with another in place of every stretch that a ship lies on; null if there is none, or none that could be walked in the time.</summary>
    private (WGWayPoint[] Way, float[] Along, WGWayStop[] Stops)? Round(WGTimetableLine line)
    {
        var (way, along) = (line.Way, line.Distances);
        var (round, far, stops, left) = (new List<WGWayPoint>(), new List<float>(), new List<WGWayStop>(), new Queue<WGWayStop>(line.Stops));
        // The first point that isn't in the new way yet, the one behind which nothing may be changed any more, and the tiles that nobody walks now.
        var (next, done, less) = (0, 0, 0f);
        for (var leg = 0; leg < way.Count - 1; leg++)
        {
            if (!Crosses(line, leg))
                continue;

            if (Past(line, done, leg) is not { } past)
            {
                leg = Beyond(line, leg) - 1;
                continue;
            }

            for (; next < past.From; next++)
            {
                round.Add(way[next]);
                far.Add(along[next] - less);
            }

            var part = past.Points.Select(point => point == way[past.From].At ? way[past.From] : point == way[past.To].At ? way[past.To] : new WGWayPoint(point, RoomBy(point))).ToList();
            Narrow(part);
            var measured = WGTimetableLine.Measure(part);
            var (from, whole) = (along[past.From] - less, along[past.To] - along[past.From]);
            var share = whole / Math.Max(measured[^1], 0.01f);
            // Most of their way was to where the ship is now, and back. They wait before her for as long, each in their place behind the first.
            if (measured[^1] < whole * Slowest)
            {
                while (left.TryPeek(out var stop) && stop.Along <= along[past.From])
                {
                    stops.Add(left.Dequeue() with { Along = stop.Along - less });
                }

                share = 1f;
                var wait = (whole - measured[^1]) / WGTimetableLine.Pace;
                while (left.TryPeek(out var stop) && stop.Along < along[past.To])
                {
                    wait += left.Dequeue().Seconds;
                }

                // A little short of where they turn, or two who walk beside each other would have one spot between them.
                var toward = way[leg + 1].At - way[past.From].At;
                var before = Math.Max(from - WGTimetableLine.Round, stops.Count > 0 ? stops[^1].Along : 0f);
                stops.Add(new WGWayStop(before, wait, WGDoing.Stand, toward.LengthSquared() > 0.01f ? Vector2.Normalize(toward) : null));
                less += whole - measured[^1];
            }

            for (var i = next > past.From ? 1 : 0; i < part.Count; i++)
            {
                round.Add(part[i]);
                far.Add(from + measured[i] * share);
            }

            next = past.To + 1;
            done = past.To;
            leg = past.To - 1;
        }

        if (next == 0)
            return null;

        for (; next < way.Count; next++)
        {
            round.Add(way[next]);
            far.Add(along[next] - less);
        }

        stops.AddRange(left.Select(stop => stop with { Along = stop.Along - less }));
        return (round.ToArray(), far.ToArray(), stops.ToArray());
    }

    /// <summary>
    /// A way past what lies on a line from one of its legs on, and the points of the line that it joins. If there is none, but
    /// they come back to her later, it is the way to there: they miss whatever is behind her.
    /// </summary>
    private (int From, int To, List<Vector2> Points)? Past(WGTimetableLine line, int done, int leg)
    {
        var (way, along) = (line.Way, line.Distances);
        for (var last = Beyond(line, leg); last >= 0; last = ComesBack(line, last, way[leg].At))
        {
            var tried = (-1, -1);
            foreach (var leaves in Leaves)
            {
                var from = leg;
                while (from > done && along[leg] - along[from] < leaves && !IsHome(line, from) && !line.IsStep(from - 1) && Open(way[from - 1].At))
                    from--;

                var to = last;
                while (to < way.Count - 1 && !IsHome(line, to) && !line.IsStep(to))
                {
                    // Another ship, or the same one again: there is one way past both.
                    if (Crosses(line, to))
                        to = last = Beyond(line, to);
                    else if (along[to] - along[last] < leaves && Open(way[to + 1].At))
                        to++;
                    else
                        break;
                }

                if (tried == (from, to))
                    break;

                tried = (from, to);
                if (Between(way[from].At, way[to].At) is { } points && Length(points) <= (along[to] - along[from]) * Longest)
                    return (from, to, points);
            }
        }

        return null;
    }

    /// <summary>The first point behind a ship to which a line comes back from another, before it leads home or over the edge. -1 if it doesn't.</summary>
    private int ComesBack(WGTimetableLine line, int point, Vector2 to)
    {
        for (; point < line.Way.Count - 1 && !IsHome(line, point) && !line.IsStep(point); point++)
        {
            if (Crosses(line, point) && (line.Way[point].At - to).Length() < Leaves[^1])
                return Beyond(line, point);
        }

        return -1;
    }

    /// <summary>The room to either side of a point on a way round, measured from the point itself. Beside a ship it is what her berth leaves.</summary>
    private float RoomBy(Vector2 at)
    {
        var (tile, room) = (Tile(at), MostRoom);
        for (var x = -3; x <= 3; x++)
        for (var y = -3; y <= 3; y++)
        {
            var beside = tile + new Vector2i(x, y);
            if (!IsBarred(beside))
                continue;

            var off = new Vector2(Math.Max(0f, Math.Abs(beside.X - at.X) - 0.5f), Math.Max(0f, Math.Abs(beside.Y - at.Y) - 0.5f)).Length();
            room = Math.Min(room, Math.Max(0f, off - Shoulders));
        }

        return room;
    }

    /// <summary>The first point after a leg from which the line is clear of ships again.</summary>
    private int Beyond(WGTimetableLine line, int leg)
    {
        var point = leg + 1;
        while (point < line.Way.Count - 1 && Crosses(line, point))
            point++;
        return point;
    }

    /// <summary>Whether a leg of a line goes over a ship, or closer by than anybody walks.</summary>
    private bool Crosses(WGTimetableLine line, int leg)
    {
        if (line.IsStep(leg))
            return false;

        var (from, to) = (line.Way[leg].At, line.Way[leg + 1].At);
        var parts = Math.Max(1, (int) MathF.Ceiling((to - from).Length() * 2f));
        for (var n = 0; n <= parts; n++)
        {
            if (Under(Tile(Vector2.Lerp(from, to, (float) n / parts))) > 0)
                return true;
        }

        return false;
    }

    /// <summary>Whether there is something on a tile that nobody could reach over. What is left to a ship has room for whoever walks beside somebody.</summary>
    private bool IsBarred(Vector2i tile) => this[tile] == 0 && !(_wide && Under(tile) == Berth);

    /// <summary>Whether two can't walk over a tile beside each other.</summary>
    private bool IsNarrow(Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (IsBarred(tile + new Vector2i(x, y)))
                return true;
        }

        return false;
    }

    private byte Under(Vector2i tile) => Math.Abs(tile.X) > _reach || Math.Abs(tile.Y) > _reach ? (byte) 0 : _under[Index(tile)];

    private static bool IsHome(WGTimetableLine line, int point)
    {
        foreach (var stop in line.Stops)
        {
            if (stop.Doing == WGDoing.Home && MathF.Abs(stop.Along - line.Distances[point]) < 0.01f)
                return true;
        }

        return false;
    }

    private static float Length(List<Vector2> points)
    {
        var length = 0f;
        for (var i = 1; i < points.Count; i++)
        {
            length += (points[i] - points[i - 1]).Length();
        }

        return length;
    }

    /// <summary>The way over open ground from one place to another. Whichever of them a ship lies on is moved to where there is room.</summary>
    private List<Vector2>? Between(Vector2 from, Vector2 to)
    {
        if (Firm(from) is not { } start || Firm(to) is not { } goal || IsShut(from, start) || IsShut(to, goal))
            return null;

        if (!_rounds.TryGetValue((start, goal), out var found))
        {
            found = Find(start, goal) is { } cells ? Straighten(cells) : null;
            _rounds[(start, goal)] = found;
            _rounds[(goal, start)] = found?.Reverse().ToArray();
        }

        if (found == null)
            return null;

        var points = found.ToList();
        if (points.Count < 2)
            points.Add(points[0]);
        // One that is closed with no ship on it is behind the church's door, or right at the edge of the world.
        if (Open(from))
            points[0] = from;
        else if (Under(Tile(from)) == 0)
            points.Insert(0, from);
        if (Open(to))
            points[^1] = to;
        else if (Under(Tile(to)) == 0)
            points.Add(to);
        return points;
    }

    /// <summary>Whether a place with no ship on it is too far from open ground for anybody to come to it but by their own way.</summary>
    private bool IsShut(Vector2 at, Vector2i near) => Under(Tile(at)) == 0 && (Point(near) - at).LengthSquared() > Joins * Joins;

    /// <summary>The tile of a place, or the nearest that can be walked on.</summary>
    private Vector2i? Firm(Vector2 at)
    {
        const int most = 40;
        var tile = Tile(at);
        for (var ring = 0; ring <= most; ring++)
        {
            Vector2i? best = null;
            for (var x = -ring; x <= ring; x++)
            for (var y = -ring; y <= ring; y += Math.Abs(x) == ring ? 1 : Math.Max(1, ring * 2))
            {
                var beside = tile + new Vector2i(x, y);
                if (this[beside] > 0 && (best is not { } known || (Point(beside) - at).LengthSquared() < (Point(known) - at).LengthSquared()))
                    best = beside;
            }

            if (best != null)
                return best;
        }

        return null;
    }

    /// <summary>The cheapest way from one tile to another over the board, both of them in it.</summary>
    private List<Vector2i>? Find(Vector2i from, Vector2i to)
    {
        Array.Fill(_spent, int.MaxValue);
        var (start, goal) = (Index(from), Index(to));
        var queue = new PriorityQueue<(int At, int Spent), int>();
        _spent[start] = 0;
        queue.Enqueue((start, 0), 0);
        for (var looked = 0; looked < Looks && queue.TryDequeue(out var next, out _); looked++)
        {
            var (at, spent) = next;
            if (at == goal)
                break;

            if (spent > _spent[at])
                continue;

            var tile = TileAt(at);
            foreach (var (step, length) in Steps)
            {
                var beside = tile + step;
                if (this[beside] == 0 || step.X != 0 && step.Y != 0 && (this[tile + new Vector2i(step.X, 0)] == 0 || this[tile + new Vector2i(0, step.Y)] == 0))
                    continue;

                var total = spent + length * (this[beside] + (IsNarrow(beside) ? Narrows : 0));
                var index = Index(beside);
                if (total >= _spent[index])
                    continue;

                _spent[index] = total;
                _before[index] = at;
                var (x, y) = (Math.Abs(to.X - beside.X), Math.Abs(to.Y - beside.Y));
                queue.Enqueue((index, total), total + Trodden * (10 * Math.Max(x, y) + 4 * Math.Min(x, y)));
            }
        }

        if (_spent[goal] == int.MaxValue)
            return null;

        var cells = new List<Vector2i> { to };
        for (var at = goal; at != start; at = _before[at])
        {
            cells.Add(TileAt(_before[at]));
        }

        cells.Reverse();
        return cells;
    }
}
