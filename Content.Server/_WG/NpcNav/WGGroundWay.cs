using System.Numerics;

namespace Content.Server._WG.NpcNav;

/// <summary>
/// What a path over a planet's ground knows before it starts: the ships near it, and how many steps it is to its goal from
/// anywhere, going round those in the way. Walls and trees are left for the search itself to find.
/// </summary>
public sealed class WGGroundWay
{
    /// <summary>Most tiles measured round the ships in the way of one path.</summary>
    private const int MostMeasured = 160 * 160;

    private const ushort Shut = ushort.MaxValue;
    private const ushort Unknown = Shut - 1;

    public readonly EntityUid Ground;

    /// <summary>The tiles round the ships in the way, if there are any.</summary>
    public readonly Box2i? Around;

    /// <summary>Tiles the search has looked at so far.</summary>
    public int Looked;

    private readonly List<WGHullOutline> _ships;
    private readonly Vector2 _from;
    private readonly Vector2 _to;
    private readonly Vector2 _aside;
    private readonly Vector2i _goal;
    private readonly bool _goalOpen;

    /// <summary>Whether a ship too large to be measured with the others reaches in among the tiles measured.</summary>
    private readonly bool _partly;

    /// <summary>Steps to the goal from each tile of <see cref="Around"/>.</summary>
    private ushort[]? _steps;

    /// <param name="ground">The planet's ground.</param>
    /// <param name="from">Where the path starts, on the ground.</param>
    /// <param name="to">Where it is to end.</param>
    /// <param name="ships">The ships anywhere near.</param>
    public WGGroundWay(EntityUid ground, Vector2 from, Vector2 to, List<WGHullOutline> ships)
    {
        Ground = ground;
        _from = from;
        _to = to;
        _ships = ships;
        _goal = to.Floored();
        _goalOpen = !ships.Exists(ship => ship.IsUnder(to));
        var line = to - from;
        _aside = line.LengthSquared() > 0.01f ? Vector2.Normalize(new Vector2(-line.Y, line.X)) : Vector2.Zero;
        Around = InTheWay(out _partly);
    }

    /// <summary>
    /// Counts the steps to the goal round the ships in the way. False if they leave no way to within
    /// <paramref name="range"/> of it.
    /// </summary>
    public bool Measure(float range)
    {
        if (Around is not { } box)
            return true;

        var steps = new ushort[box.Area];
        Array.Fill(steps, Unknown);
        foreach (var ship in _ships)
        {
            for (var x = Math.Max(box.Left, ship.Box.Left); x < Math.Min(box.Right, ship.Box.Right); x++)
            for (var y = Math.Max(box.Bottom, ship.Box.Bottom); y < Math.Min(box.Top, ship.Box.Top); y++)
            {
                var tile = new Vector2i(x, y);
                if (ship.Room(tile) != WGHullRoom.Open)
                    steps[Index(box, tile)] = Shut;
            }
        }

        _steps = steps;

        if (box.ContainsTile(_goal))
            StartInside(box, range);
        else
            StartOutside(box);

        Spread(box);
        var start = _from.Floored();
        return _partly || Room(start) != WGHullRoom.Open || _steps[Index(box, Nearest(box, start))] < Unknown;
    }

    /// <summary>The fewest steps to the goal from a tile, as far as the ships go.</summary>
    public int Steps(Vector2i tile)
    {
        var straight = Steps(tile, _goal);
        if (_steps == null || Around is not { } box)
            return straight;

        var nearest = Nearest(box, tile);
        if (nearest != tile && !box.ContainsTile(_goal) && !IsBetween(box, tile))
            return straight;

        var left = _steps[Index(box, nearest)];
        return left >= Unknown ? straight : Math.Max(straight, left + Steps(tile, nearest));
    }

    /// <summary>
    /// What a search reckons is left of the way from a point. Of ways equally long, the one along the straight line comes
    /// first.
    /// </summary>
    public float Guess(Vector2 at)
    {
        return Steps(at.Floored()) * 1.001f + MathF.Abs(Vector2.Dot(at - _from, _aside)) * 0.002f;
    }

    /// <summary>
    /// Whether a ship keeps someone from stepping from one tile to the next. Whoever stands too close to her already may
    /// go along her side until there is room; <paramref name="tight"/> tells of it.
    /// </summary>
    public bool Bars(Vector2i from, Vector2i to, out bool tight)
    {
        tight = false;
        if (_ships.Count == 0 || to == _goal && _goalOpen)
            return false;

        var room = Room(to);
        tight = room == WGHullRoom.Tight && Room(from) != WGHullRoom.Open;
        return room != WGHullRoom.Open && !tight;
    }

    private WGHullRoom Room(Vector2i tile)
    {
        var room = WGHullRoom.Open;
        if (_steps != null && Around is { } box && box.ContainsTile(tile) && _steps[Index(box, tile)] != Shut)
            return room;

        foreach (var ship in _ships)
        {
            var hers = ship.Room(tile);
            if (hers > room)
                room = hers;
        }

        return room;
    }

    /// <summary>
    /// The tiles round every ship that stands between start and goal or round either, and round those standing close to
    /// such a ship.
    /// </summary>
    private Box2i? InTheWay(out bool partly)
    {
        var span = new Box2i(_goal, _goal + Vector2i.One).UnionTile(_from.Floored());
        var rest = new List<WGHullOutline>(_ships);
        Box2i? around = null;
        for (var i = 0; i < rest.Count; i++)
        {
            var hers = rest[i].Box.Enlarged(1);
            if (rest[i].Box.Area == 0 || !hers.Intersects(span) && around?.Intersects(hers) != true)
                continue;

            var both = around?.Union(hers) ?? hers;
            // She is still walked round, without being reckoned with beforehand.
            if (both.Area > MostMeasured)
                continue;

            around = both;
            rest.RemoveAt(i);
            i = -1;
        }

        partly = around is { } box && rest.Exists(ship => ship.Box.Area > 0 && ship.Box.Intersects(box));
        return around;
    }

    /// <summary>With the goal among the tiles measured: it is reached from every open one within range of it.</summary>
    private void StartInside(Box2i box, float range)
    {
        if (_goalOpen)
            _steps![Index(box, _goal)] = 0;

        var reach = (int) MathF.Ceiling(range);
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        {
            var tile = _goal + new Vector2i(x, y);
            if (box.ContainsTile(tile) && _steps![Index(box, tile)] == Unknown
                && Vector2.Distance(tile + new Vector2(0.5f), _to) <= range)
                _steps[Index(box, tile)] = 0;
        }
    }

    /// <summary>With the goal elsewhere: from the sides that face it, it is straight there.</summary>
    private void StartOutside(Box2i box)
    {
        for (var y = box.Bottom; y < box.Top; y++)
        {
            if (_goal.X < box.Left)
                Begin(new Vector2i(box.Left, y));
            else if (_goal.X >= box.Right)
                Begin(new Vector2i(box.Right - 1, y));
        }

        for (var x = box.Left; x < box.Right; x++)
        {
            if (_goal.Y < box.Bottom)
                Begin(new Vector2i(x, box.Bottom));
            else if (_goal.Y >= box.Top)
                Begin(new Vector2i(x, box.Top - 1));
        }

        void Begin(Vector2i tile)
        {
            var index = Index(box, tile);
            if (_steps![index] != Shut)
                _steps[index] = (ushort) Steps(tile, _goal);
        }
    }

    /// <summary>Carries the count from tile to tile, to and fro, until nothing gets any shorter.</summary>
    private void Spread(Box2i box)
    {
        var steps = _steps!;
        var height = box.Height;
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var i = 0; i < steps.Length; i++)
            {
                Pass(i, i % height > 0 ? i - 1 : -1);
                Pass(i, i - height);
            }

            for (var i = steps.Length - 1; i >= 0; i--)
            {
                Pass(i, i % height < height - 1 ? i + 1 : -1);
                Pass(i, i + height < steps.Length ? i + height : -1);
            }
        }

        void Pass(int to, int from)
        {
            if (from < 0 || steps[to] == Shut || steps[from] >= Unknown || steps[from] + 1 >= steps[to])
                return;

            steps[to] = (ushort) (steps[from] + 1);
            changed = true;
        }
    }

    /// <summary>Whether the tiles measured lie squarely between the goal and a tile, both outside them.</summary>
    private bool IsBetween(Box2i box, Vector2i tile)
    {
        return Apart(tile.X, _goal.X, box.Left, box.Right) && Within(tile.Y, _goal.Y, box.Bottom, box.Top)
            || Apart(tile.Y, _goal.Y, box.Bottom, box.Top) && Within(tile.X, _goal.X, box.Left, box.Right);

        static bool Apart(int a, int b, int low, int high) => a < low && b >= high || b < low && a >= high;
        static bool Within(int a, int b, int low, int high) => Math.Min(a, b) >= low && Math.Max(a, b) < high;
    }

    private static int Steps(Vector2i from, Vector2i to)
    {
        return Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y);
    }

    private static Vector2i Nearest(Box2i box, Vector2i tile)
    {
        return new Vector2i(Math.Clamp(tile.X, box.Left, box.Right - 1), Math.Clamp(tile.Y, box.Bottom, box.Top - 1));
    }

    private static int Index(Box2i box, Vector2i tile)
    {
        return (tile.X - box.Left) * box.Height + tile.Y - box.Bottom;
    }
}
