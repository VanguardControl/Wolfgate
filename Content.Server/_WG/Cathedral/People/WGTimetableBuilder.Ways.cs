using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Strange;

namespace Content.Server._WG.Cathedral.People;

/// <summary>The board of what can be walked on, and the ways over it that every line is put together from.</summary>
public sealed partial class WGTimetableBuilder
{
    /// <summary>A place people come and go to: the end of a way, what they do there, whether anyone lives there, and which way they look if it isn't the way they came.</summary>
    private readonly record struct Place(int Node, WGDoing Doing, bool Home = false, bool Lamp = false, Vector2? Faces = null);

    /// <summary>A way from one node to another, its points in order.</summary>
    private sealed record Leg(int From, int To, Vector2[] Points, float Length);

    /// <summary>Points of a road between two nodes.</summary>
    private const int RoadStep = 4;

    /// <summary>Half of what somebody takes up in width, and the most room there is ever reckoned to be to either side of a way.</summary>
    private const float Shoulders = 0.6f, MostRoom = 1.8f;

    /// <summary>Tiles from the middle of the road that repeats to the outside of its verge.</summary>
    private const float LongRoadVerge = 4.5f;

    /// <summary>A chapel's door, from its middle, before it is turned; the tile before it.</summary>
    private static readonly Vector2i ChapelDoor = new(0, -WGCathedralPlanner.ChapelSize / 2 - 2);

    private static readonly (Vector2i Step, int Cost)[] Steps =
    {
        (new Vector2i(1, 0), 10), (new Vector2i(-1, 0), 10), (new Vector2i(0, 1), 10), (new Vector2i(0, -1), 10),
        (new Vector2i(1, 1), 14), (new Vector2i(1, -1), 14), (new Vector2i(-1, 1), 14), (new Vector2i(-1, -1), 14),
    };

    /// <summary>What a tile costs to cross, 0 where nobody can.</summary>
    private byte[] _board = Array.Empty<byte>();

    /// <summary>What <see cref="RoomAt"/> has found, in hundredths of a tile and one more.</summary>
    private byte[] _room = Array.Empty<byte>();
    private int _reach, _size;

    private readonly List<Vector2> _nodes = new();
    private readonly List<List<(int Leg, bool Back)>> _from = new();
    private readonly List<Leg> _legs = new();
    private readonly List<Place> _places = new();
    private readonly Dictionary<int, (float[] Distance, int[] Leg)> _trees = new();

    private void LayBoard()
    {
        _reach = _plan.Radius;
        _size = _reach * 2 + 1;
        _board = new byte[_size * _size];
        _room = new byte[_size * _size];
        foreach (var (tile, cell) in _plan.Cells)
        {
            this[tile] = Repeats(tile) ? (byte) 0 : Cost(cell);
        }

        foreach (var fitting in _plan.Fittings)
        {
            this[fitting.Tile] = 0;
        }
    }

    /// <summary>Whether a tile is on the road that repeats or its verges. Nobody who lives here sets foot there.</summary>
    private bool Repeats(Vector2i tile) => _plan.LongRoad is { } road && WGLongRoad.IsBy(Point(tile), road.Third, LongRoadVerge);

    /// <summary>What it costs to cross a tile of the plan, 0 where nobody can or should.</summary>
    public static byte Cost(WGCathedralCell cell)
    {
        return cell switch
        {
            WGCathedralCell.Road or WGCathedralCell.Path or WGCathedralCell.Bridge or WGCathedralCell.Walk => 10,
            WGCathedralCell.Yard or WGCathedralCell.Candles or WGCathedralCell.Mirror => 14,
            WGCathedralCell.Verge => 16,
            WGCathedralCell.Close => 25,
            _ => 0,
        };
    }

    private byte this[Vector2i tile]
    {
        get => Math.Abs(tile.X) > _reach || Math.Abs(tile.Y) > _reach ? (byte) 0 : _board[Index(tile)];
        set
        {
            if (Math.Abs(tile.X) <= _reach && Math.Abs(tile.Y) <= _reach)
                _board[Index(tile)] = value;
        }
    }

    private int Index(Vector2i tile) => (tile.Y + _reach) * _size + tile.X + _reach;

    private Vector2i TileAt(int index) => new(index % _size - _reach, index / _size - _reach);

    private static Vector2i Tile(Vector2 p) => new((int) MathF.Round(p.X), (int) MathF.Round(p.Y));

    private static Vector2 Point(Vector2i tile) => new(tile.X, tile.Y);

    /// <summary>Joins the roads, the ring, every place's own way and the footpath between the chapels into one web.</summary>
    private void DrawWays()
    {
        var ring = Ring();
        foreach (var road in _plan.Roads)
        {
            var last = ring[road.Bearing];
            for (var i = RoadStep; ; i += RoadStep)
            {
                var at = Math.Min(i, road.Walked.Length - 1);
                var node = Node(road.Walked[at]);
                Join(last, node, road.Walked[Math.Max(0, i - RoadStep)..(at + 1)]);
                last = node;
                if (at == road.Walked.Length - 1)
                    break;
            }
        }

        var joined = _nodes.Count;
        // Over the edge, from the end of each road to the end of the one opposite.
        var half = _plan.Roads.Length / 2;
        for (var k = 0; k < half; k++)
        {
            var (here, there) = (_plan.Roads[k].Line[^1], _plan.Roads[k + half].Line[^1]);
            var over = Outward(here);
            Join(Nearest(here, joined), Nearest(there, joined), over.Concat(Outward(there).Reverse()).ToArray());
        }

        AddLamps(joined);
        AddPlaces(joined);
    }

    /// <summary>From the end of a road straight out to where somebody steps over the edge.</summary>
    private Vector2[] Outward(Vector2 end)
    {
        var away = Vector2.Normalize(end);
        var steps = Math.Max(1, (int) MathF.Ceiling((_edge - end.Length()) / 1.5f));
        return Enumerable.Range(0, steps + 1).Select(i => end + away * (_edge - end.Length()) * i / steps).ToArray();
    }

    /// <summary>The ring round the church, with a node where every road meets it.</summary>
    private Dictionary<float, int> Ring()
    {
        const int parts = 60;
        var bearings = _plan.Roads.Select(road => road.Bearing)
            .Concat(Enumerable.Range(0, parts).Select(i => MathF.Tau * i / parts))
            .Order().ToList();
        var nodes = new Dictionary<float, int>();
        int first = -1, last = -1;
        foreach (var bearing in bearings)
        {
            var node = Node(WGCathedralPlanner.Way(bearing) * WGCathedralPlanner.RingRadius);
            nodes[bearing] = node;
            if (last >= 0)
                Join(last, node, new[] { _nodes[last], _nodes[node] });
            else
                first = node;
            last = node;
        }

        Join(last, first, new[] { _nodes[last], _nodes[first] });
        return nodes;
    }

    /// <summary>Somebody kneels at a lamp, or by the first grave behind it, on every road and round the ring.</summary>
    private void AddLamps(int joined)
    {
        foreach (var road in _plan.Roads)
        {
            for (var i = _random.Next(3); i < road.Lamps.Length; i += 3)
            {
                var lamp = Point(road.Lamps[i]);
                var node = Nearest(lamp, joined);
                var middle = road.Line.MinBy(p => (p - lamp).LengthSquared());
                // Just short of the lamp and a step along from it, so that nobody kneels in its light's foot.
                var spot = middle + (lamp - middle) * 0.62f;
                if (!Open(spot))
                    continue;

                var place = Node(spot);
                Join(node, place, new[] { _nodes[node], spot });
                _places.Add(new Place(place, WGDoing.Kneel, Lamp: true));
            }
        }
    }

    private void AddPlaces(int joined)
    {
        var tree = Spread(Enumerable.Range(0, joined).Select(i => Tile(_nodes[i])), avoidRoads: false);
        var roots = new Dictionary<Vector2i, int>();
        for (var i = 0; i < joined; i++)
        {
            roots.TryAdd(Tile(_nodes[i]), i);
        }

        void Add(Vector2i spot, WGDoing doing, bool home = false, Vector2? faces = null)
        {
            if (Climb(tree, spot) is not { } cells || !roots.TryGetValue(cells[^1], out var root))
                return;

            var points = Straighten(cells);
            points[^1] = _nodes[root];
            var node = Node(points[0]);
            Join(node, root, points);
            _places.Add(new Place(node, doing, home, Faces: faces));
        }

        foreach (var site in _plan.Sites)
        {
            if (site is { Map: { } scene, Kind: WGCathedralSiteKind.Scene })
            {
                foreach (var spot in scene.Homes)
                {
                    Add(site.Heart + WGCathedralPlanner.Turn(spot, site.Quarter), WGDoing.Kneel, faces: Point(WGCathedralPlanner.Turn(Vector2i.Up, site.Quarter)));
                }
            }
            else if (site.Map is { } map)
            {
                foreach (var home in map.Homes)
                {
                    Add(site.Heart + WGCathedralPlanner.Turn(home, site.Quarter), site.Kind == WGCathedralSiteKind.Village ? WGDoing.Home : WGDoing.Kneel, home: true);
                }
            }

            switch (site.Kind)
            {
                case WGCathedralSiteKind.Village or WGCathedralSiteKind.Well:
                    Add(site.Heart + new Vector2i(_random.Next(2) == 0 ? 2 : -2, -1), WGDoing.Stand);
                    break;

                case WGCathedralSiteKind.Candles or WGCathedralSiteKind.Mirror:
                    for (var n = 0; n < 2; n++)
                        Add(site.Heart + new Vector2i(_random.Next(-9, 10), _random.Next(-9, 10)), WGDoing.Kneel);
                    break;
            }
        }

        // The footpath from chapel to chapel, and each chapel's door.
        var doors = new List<(int Node, Vector2i Tile)>();
        foreach (var chapel in _plan.Chapels)
        {
            var door = chapel.Centre + WGCathedralPlanner.Turn(ChapelDoor, chapel.Quarter);
            var had = _places.Count;
            Add(door, WGDoing.Kneel, home: true);
            if (_places.Count > had)
                doors.Add((_places[^1].Node, door));
        }

        for (var i = 0; i < doors.Count && doors.Count > 1; i++)
        {
            var next = doors[(i + 1) % doors.Count];
            if (Climb(Spread(new[] { doors[i].Tile }, avoidRoads: true), next.Tile) is { } cells)
                Join(next.Node, doors[i].Node, Straighten(cells));
        }
    }

    private int Node(Vector2 at)
    {
        _nodes.Add(at);
        _from.Add(new List<(int, bool)>());
        return _nodes.Count - 1;
    }

    private void Join(int from, int to, Vector2[] points)
    {
        var length = WGTimetableLine.Measure(points.Select(p => new WGWayPoint(p, 0f)).ToArray())[^1];
        _legs.Add(new Leg(from, to, points, length));
        _from[from].Add((_legs.Count - 1, false));
        _from[to].Add((_legs.Count - 1, true));
    }

    private int Nearest(Vector2 at, int among)
    {
        return Enumerable.Range(0, among).MinBy(i => (_nodes[i] - at).LengthSquared());
    }

    private float Distance(int from, int to) => Tree(from).Distance[to];

    /// <summary>The shortest ways from a node to every other.</summary>
    private (float[] Distance, int[] Leg) Tree(int from)
    {
        if (_trees.TryGetValue(from, out var known))
            return known;

        var distance = new float[_nodes.Count];
        var by = new int[_nodes.Count];
        Array.Fill(distance, float.MaxValue);
        Array.Fill(by, -1);
        distance[from] = 0f;
        var queue = new PriorityQueue<int, float>();
        queue.Enqueue(from, 0f);
        while (queue.TryDequeue(out var node, out var d))
        {
            if (d > distance[node])
                continue;

            foreach (var (index, back) in _from[node])
            {
                var leg = _legs[index];
                var next = back ? leg.From : leg.To;
                if (d + leg.Length >= distance[next])
                    continue;

                distance[next] = d + leg.Length;
                by[next] = index;
                queue.Enqueue(next, distance[next]);
            }
        }

        return _trees[from] = (distance, by);
    }

    /// <summary>Adds the points of the shortest way from one node to another.</summary>
    private void Route(int from, int to, List<WGWayPoint> way)
    {
        var by = Tree(from).Leg;
        var legs = new List<(Leg Leg, bool Back)>();
        for (var node = to; node != from;)
        {
            var leg = _legs[by[node]];
            var back = leg.From == node;
            legs.Add((leg, back));
            node = back ? leg.To : leg.From;
        }

        legs.Reverse();
        var points = new List<Vector2>();
        if (way.Count == 0)
            points.Add(_nodes[from]);
        foreach (var (leg, back) in legs)
        {
            points.AddRange((back ? leg.Points.Reverse() : leg.Points).Skip(1));
        }

        foreach (var point in points)
        {
            way.Add(new WGWayPoint(point, RoomAt(point)));
        }
    }

    /// <summary>Takes in the room at each point to the least there is a little before and after it, so nobody clips a gatepost.</summary>
    private static void Narrow(List<WGWayPoint> way)
    {
        const float reach = 2f;
        var least = new float[way.Count];
        for (var i = 0; i < way.Count; i++)
        {
            least[i] = way[i].Room;
            foreach (var step in new[] { -1, 1 })
            {
                for (var j = i + step; j >= 0 && j < way.Count && (way[j].At - way[i].At).LengthSquared() <= reach * reach; j += step)
                {
                    least[i] = Math.Min(least[i], way[j].Room);
                }
            }
        }

        for (var i = 0; i < way.Count; i++)
        {
            way[i] = way[i] with { Room = least[i] };
        }
    }

    /// <summary>How far off a point somebody can walk, whichever way they go: to the nearest thing that bars them, less their shoulders.</summary>
    private float RoomAt(Vector2 at)
    {
        var tile = Tile(at);
        if (this[tile] == 0)
            return 0f;

        ref var known = ref _room[Index(tile)];
        if (known > 0)
            return (known - 1) / 100f;

        var room = MostRoom;
        for (var x = -3; x <= 3; x++)
        for (var y = -3; y <= 3; y++)
        {
            if (this[tile + new Vector2i(x, y)] > 0)
                continue;

            var off = new Vector2(Math.Max(0f, Math.Abs(x) - 0.5f), Math.Max(0f, Math.Abs(y) - 0.5f)).Length();
            room = Math.Min(room, Math.Max(0f, off - Shoulders));
        }

        known = (byte) (room * 100f + 1f);
        return (known - 1) / 100f;
    }

    private bool Open(Vector2 at) => this[Tile(at)] > 0;

    /// <summary>The cheapest way back from every tile to the nearest of some, as the tile to go to next.</summary>
    private int[] Spread(IEnumerable<Vector2i> starts, bool avoidRoads)
    {
        var next = new int[_board.Length];
        var cost = new int[_board.Length];
        Array.Fill(next, -1);
        Array.Fill(cost, int.MaxValue);
        var queue = new PriorityQueue<int, int>();
        foreach (var start in starts)
        {
            if (this[start] == 0)
                continue;

            var at = Index(start);
            next[at] = at;
            cost[at] = 0;
            queue.Enqueue(at, 0);
        }

        while (queue.TryDequeue(out var at, out var spent))
        {
            if (spent > cost[at])
                continue;

            var tile = TileAt(at);
            foreach (var (step, length) in Steps)
            {
                var to = tile + step;
                if (this[to] == 0 || step.X != 0 && step.Y != 0 && (this[tile + new Vector2i(step.X, 0)] == 0 || this[tile + new Vector2i(0, step.Y)] == 0))
                    continue;

                var ground = this[to] + (avoidRoads && _plan.Cells.GetValueOrDefault(to) == WGCathedralCell.Road ? 15 : 0) + (Tight(to) ? 6 : 0);
                var total = spent + length * ground;
                var index = Index(to);
                if (total >= cost[index])
                    continue;

                cost[index] = total;
                next[index] = at;
                queue.Enqueue(index, total);
            }
        }

        return next;
    }

    /// <summary>Whether something bars a tile next to this one, so that ways keep off walls where they can.</summary>
    private bool Tight(Vector2i tile)
    {
        return this[tile + Vector2i.Up] == 0 || this[tile + Vector2i.Down] == 0 || this[tile + Vector2i.Left] == 0 || this[tile + Vector2i.Right] == 0;
    }

    /// <summary>The tiles from a place to where a spread began; null if it never came here.</summary>
    private List<Vector2i>? Climb(int[] tree, Vector2i from)
    {
        if (this[from] == 0 || tree[Index(from)] < 0)
            return null;

        var cells = new List<Vector2i> { from };
        for (var at = Index(from); tree[at] != at; at = tree[at])
        {
            cells.Add(TileAt(tree[at]));
        }

        return cells;
    }

    /// <summary>The same way with as few corners as there is room for.</summary>
    private Vector2[] Straighten(List<Vector2i> cells)
    {
        var points = new List<Vector2> { Point(cells[0]) };
        for (var i = 0; i < cells.Count - 1;)
        {
            var far = i + 1;
            for (var next = Math.Min(cells.Count - 1, i + 24); next > i + 1; next--)
            {
                if (!IsClear(Point(cells[i]), Point(cells[next])))
                    continue;

                far = next;
                break;
            }

            // Points close enough together that the room at each holds for what lies between.
            var (from, to) = (Point(cells[i]), Point(cells[far]));
            var parts = Math.Max(1, (int) MathF.Ceiling((to - from).Length() / 1.5f));
            for (var n = 1; n <= parts; n++)
            {
                points.Add(from + (to - from) * n / parts);
            }

            i = far;
        }

        return points.ToArray();
    }

    /// <summary>Whether somebody can walk straight from one point to another without their shoulders touching anything, and without crossing what the way went round.</summary>
    private bool IsClear(Vector2 from, Vector2 to)
    {
        var shuns = this[Tile(from)] != Shunned && this[Tile(to)] != Shunned;
        var way = to - from;
        var length = way.Length();
        var across = new Vector2(-way.Y, way.X) / length;
        for (var s = 0f; s <= length; s += 0.25f)
        {
            var at = from + way * (s / length);
            if (!Open(at) || !Open(at + across * 0.4f) || !Open(at - across * 0.4f) || shuns && this[Tile(at)] == Shunned
                || _wide && (IsBarred(Tile(at + across * ForTwo)) || IsBarred(Tile(at - across * ForTwo))))
                return false;
        }

        return true;
    }

    /// <summary>The tile before a chapel's door, from the middle of the church.</summary>
    public static Vector2 DoorOf(WGCathedralChapelSite chapel) => Turned(ChapelDoor, chapel);

    private static Vector2 Turned(Vector2i off, WGCathedralChapelSite chapel)
    {
        return Point(chapel.Centre + WGCathedralPlanner.Turn(off, chapel.Quarter));
    }
}
