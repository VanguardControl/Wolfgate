using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using System.Linq;
using System.Numerics;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>Plans the Shard's roads, chapels, villages and graveyards. Pure: the same seed gives the same world.</summary>
public sealed partial class WGCathedralPlanner
{
    /// <summary>The church's footprint, which is never scaled.</summary>
    public const int ChurchWidth = 61, ChurchLength = 97;

    /// <summary>How far the open ground round the church reaches, and the middle of the road that rings it.</summary>
    public const int CloseRadius = 70, RingRadius = 66;

    /// <summary>A chapel's footprint and the reach of the yard round it.</summary>
    public const int ChapelSize = 25, ChapelYard = 24;

    /// <summary>Half a road's width; the verge is one tile more.</summary>
    private const float RoadHalf = 2.5f;

    /// <summary>Tiles between two lamps.</summary>
    private const int LampSpacing = 11;

    /// <summary>Smaller worlds than this get one pair of roads and only the places that fit.</summary>
    private const int FullRadius = 200;

    /// <summary>Where the stretch of road that repeats begins.</summary>
    public const int LongRoadFrom = WGLongRoad.From;

    /// <summary>Tiles off the road that repeats at which the footpath round it runs, and half the path's width.</summary>
    private const float PathOff = 15f, PathHalf = 1.5f;

    /// <summary>Tiles off that road at which the hedge before the footpath stands.</summary>
    public const float HedgeOff = 11f;

    /// <summary>Tiles before the stretch at which the footpath leaves the road, past it at which it comes back, short of the next lamp, and how much is taken off each of its corners.</summary>
    private const int PathFrom = 12, PathTo = 10, PathCorner = 3;

    /// <summary>The church's crossing, from its middle.</summary>
    public static readonly Vector2i Crossing = new(0, 11);

    private readonly int _radius;
    private readonly int _seed;
    private readonly Random _random;
    private readonly bool _full;
    private readonly WGCathedralMaps _maps;
    private readonly WGCathedralPlan _plan;

    /// <summary>Each road tile's distance from the nearest road's middle, out to a few tiles.</summary>
    private readonly Dictionary<Vector2i, float> _beside = new(16384);

    /// <summary>Every third point of every road's middle, to keep things off the roads.</summary>
    private readonly List<Vector2> _middles = new();

    /// <summary>The footprints of what has been placed, chapels first.</summary>
    private readonly List<Box2> _taken = new();

    private float[] _bearings = Array.Empty<float>();

    /// <summary>Which side of the road that repeats has the hedge: 1 for the left of whoever goes out along it, -1 for the right.</summary>
    private int _hedged;

    private WGCathedralPlanner(int seed, int radius, WGCathedralMaps maps)
    {
        _maps = maps;
        _seed = seed;
        _radius = radius;
        _random = new Random(seed);
        _full = radius >= FullRadius;
        _plan = new WGCathedralPlan { Radius = radius };
    }

    /// <summary>The plan of a world of this radius, with room in it for these maps.</summary>
    public static WGCathedralPlan Plan(int seed, int radius, WGCathedralMaps maps)
    {
        return new WGCathedralPlanner(seed, radius, maps).Run();
    }

    /// <summary>Turns a vector this many quarters anticlockwise.</summary>
    public static Vector2i Turn(Vector2i v, int quarter)
    {
        return (quarter & 3) switch
        {
            1 => new Vector2i(-v.Y, v.X),
            2 => -v,
            3 => new Vector2i(v.Y, -v.X),
            _ => v,
        };
    }

    /// <summary>The turn that brings something drawn to the south to face most nearly this way.</summary>
    private static int Quarter(Vector2 way)
    {
        return MathF.Abs(way.X) > MathF.Abs(way.Y) ? way.X > 0 ? 1 : 3 : way.Y > 0 ? 2 : 0;
    }

    /// <summary>A map's size once it is turned.</summary>
    private static Vector2i Turned(Vector2i size, int quarter)
    {
        return quarter % 2 == 0 ? size : new Vector2i(size.Y, size.X);
    }

    // The order matters: what is laid first stays.
    private WGCathedralPlan Run()
    {
        _plan.Church = Around(Vector2i.Zero, ChurchWidth, ChurchLength);
        DrawRoads();
        PlaceChapels();
        LayRing();
        LayRoads();
        LayChapelYards();
        LayRound();
        LayLongPath();
        PlaceSites();
        LayMarsh();
        LayLanes();
        LayShoes();
        PlaceScenes();
        LayPlaces();
        LayStrangePlaces();
        LayClose();
        LayGraves();
        LayConvoy();
        LayWoods();
        LayCrypts();
        return _plan;
    }

    private void DrawRoads()
    {
        var count = _full ? 6 : 2;
        var half = count / 2;
        var start = Next(0f, MathF.PI / 3f);
        var end = _full ? (int) (_radius * 0.9375f) : _radius - 12;
        // Two of the three pairs may hold the repeating road; the first pair is the Belfry's and the Cells'.
        var longRoad = _full ? 1 + _random.Next(2) : -1;
        _plan.Roads = new WGCathedralRoad[count];

        for (var k = 0; k < half; k++)
        {
            var bearing = start + k * MathF.PI / half + Next(-0.087f, 0.087f);
            var bends = LongRoadFrom - 14;
            if (k == longRoad)
            {
                // A third that is a whole number of tiles, so the ground repeats exactly.
                var third = new Vector2i((int) MathF.Round(22f * Cos(bearing)), (int) MathF.Round(22f * Sin(bearing)));
                bearing = Atan2(third.Y, third.X);
                bends = LongRoadFrom + (int) (third.Length * 3f) + 4;
                _plan.LongRoad = (k, third);
            }

            var along = Way(bearing);
            var across = new Vector2(-along.Y, along.X);
            var amplitude = Next(-14f, 14f) * (_full ? 1f : 0.3f);
            var phase = Next(0f, MathF.Tau);
            var frequency = Next(0.6f, 1.1f);
            var line = new Vector2[end - RingRadius + 1];
            for (var i = 0; i < line.Length; i++)
            {
                var d = RingRadius + i;
                var u = Math.Clamp((d - bends) / (float) (end - bends), 0f, 1f);
                var off = 0.6f * amplitude * Math.Min(1f, u * 4f) * (Sin(phase + u * MathF.Tau * frequency) - Sin(phase));
                line[i] = along * d + across * off;
            }

            var lamps = Lamps(line, k == longRoad ? _plan.LongRoad!.Value.Third : null);
            _plan.Roads[k] = new WGCathedralRoad { Index = k, Bearing = Wrap(bearing), Line = line, Lamps = lamps };
            _plan.Roads[k + half] = new WGCathedralRoad
            {
                Index = k + half,
                Bearing = Wrap(bearing + MathF.PI),
                Line = line.Select(p => -p).ToArray(),
                Lamps = lamps.Select(p => -p).ToArray(),
            };
        }

        foreach (var road in _plan.Roads)
        {
            for (var i = 0; i < road.Line.Length; i++)
            {
                if (i % 3 == 0)
                    _middles.Add(road.Line[i]);
            }
        }

        _bearings = _plan.Roads.Select(road => road.Bearing).ToArray();
    }

    /// <summary>Lamps on alternate sides of a road. On the stretch that repeats there are two to a third.</summary>
    private Vector2i[] Lamps(Vector2[] line, Vector2i? third)
    {
        var lamps = new List<Vector2i>();
        var side = 1;
        for (var i = 7; i < line.Length - 1; i += LampSpacing)
        {
            var d = RingRadius + i;
            if (third is { } step && d >= LongRoadFrom && d < LongRoadFrom + step.Length * 3f)
                continue;

            var across = Across(line, i);
            lamps.Add(Tile(line[i] + across * 3.5f * side));
            side = -side;
        }

        if (third is not { } v)
            return lamps.ToArray();

        var along = Vector2.Normalize(new Vector2(v.X, v.Y));
        var normal = new Vector2(-along.Y, along.X);
        for (var n = 0; n < 3; n++)
        {
            lamps.Add(Tile(along * (LongRoadFrom + v.Length * 0.25f) + normal * 3.5f) + v * n);
            lamps.Add(Tile(along * (LongRoadFrom + v.Length * 0.75f) - normal * 3.5f) + v * n);
        }

        return lamps.OrderBy(lamp => lamp.LengthSquared).ToArray();
    }

    private void PlaceChapels()
    {
        var count = _plan.Roads.Length;
        var half = count / 2;
        var others = new[]
        {
            WGCathedralChapelKind.Kennel, WGCathedralChapelKind.Slipway, WGCathedralChapelKind.OrganLoft, WGCathedralChapelKind.CharnelHouse,
        };
        _random.Shuffle(others);
        _plan.Chapels = new WGCathedralChapelSite[count];
        _plan.Bearings = new float[count];

        // Which end of the first pair rings and which end is locked up.
        var turned = _random.Next(2) == 1;
        for (var k = 0; k < half; k++)
        {
            var road = _plan.Roads[k];
            var distance = _full ? _radius * Next(0.61f, 0.672f) : _radius * 0.74f;
            var at = Math.Clamp((int) distance - RingRadius, 0, road.Line.Length - 2);
            var side = _random.Next(2) == 0 ? 1 : -1;
            var across = Across(road.Line, at) * side;
            var (first, second) = k == 0
                ? turned ? (WGCathedralChapelKind.Cells, WGCathedralChapelKind.Belfry) : (WGCathedralChapelKind.Belfry, WGCathedralChapelKind.Cells)
                : (others[k * 2 - 2], others[k * 2 - 1]);

            // Unturned, its door is to the south and it stands north of its road. The one across the world backs onto its own road.
            var turns = !_maps.Chapels.TryGetValue(first, out var map) || map.Turns;
            if (!turns && across.Y < 0f)
                across = -across;

            // Far enough that no corner stands in the road, however the road lies.
            var away = ChapelSize / 2f * (MathF.Abs(across.X) + MathF.Abs(across.Y)) + 6.5f;
            var centre = Tile(road.Line[at] + across * away);
            var quarter = !turns ? 0
                : MathF.Abs(across.X) > MathF.Abs(across.Y) ? across.X > 0 ? 3 : 1
                : across.Y > 0 ? 0 : 2;
            _plan.Chapels[k] = new WGCathedralChapelSite(first, k, centre, quarter);
            _plan.Chapels[k + half] = new WGCathedralChapelSite(second, k + half, -centre, turns ? (quarter + 2) & 3 : 0);
        }

        for (var k = 0; k < count; k++)
        {
            var centre = _plan.Chapels[k].Centre;
            _plan.Bearings[k] = Wrap(Atan2(centre.Y, centre.X));
            // The way round its walls goes with it.
            _taken.Add(Around(new Vector2(centre.X, centre.Y), ChapelSize + 12, ChapelSize + 12));
        }
    }

    private void LayRing()
    {
        for (var x = -RingRadius - 4; x <= RingRadius + 4; x++)
        for (var y = -RingRadius - 4; y <= RingRadius + 4; y++)
        {
            var off = MathF.Abs(MathF.Sqrt(x * x + y * y) - RingRadius);
            var tile = new Vector2i(x, y);
            if (off <= RoadHalf)
                Lay(tile, WGCathedralCell.Road);

            // From the great door down to the ring.
            if (Math.Abs(x) <= 2 && y < _plan.Church.Bottom && y >= -RingRadius)
                Lay(tile, WGCathedralCell.Road);
        }

        const int lamps = 38;
        for (var i = 0; i < lamps; i++)
        {
            var tile = Tile(Way(MathF.Tau * i / lamps) * (RingRadius + 3.6f));
            if (_middles.All(p => (p - new Vector2(tile.X, tile.Y)).LengthSquared() > 16f))
                _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Lamp, tile));
        }
    }

    private void LayRoads()
    {
        foreach (var road in _plan.Roads)
        {
            for (var i = 0; i < road.Line.Length * 2 - 1; i++)
            {
                var p = i % 2 == 0 ? road.Line[i / 2] : (road.Line[i / 2] + road.Line[i / 2 + 1]) / 2f;
                var middle = Tile(p);
                for (var x = -4; x <= 4; x++)
                for (var y = -4; y <= 4; y++)
                {
                    var tile = middle + new Vector2i(x, y);
                    var off = (new Vector2(tile.X, tile.Y) - p).Length();
                    if (!_beside.TryGetValue(tile, out var known) || off < known)
                        _beside[tile] = off;
                }
            }

            if (_plan.LongRoad is { } repeat && repeat.Road == road.Index % (_plan.Roads.Length / 2))
                Repeat(road.Index == repeat.Road ? repeat.Third : -repeat.Third);

            foreach (var lamp in road.Lamps)
                _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Lamp, lamp));

            // Whoever comes in by it leaves their shoes at its last lamp.
            var last = road.Lamps[^1];
            var outward = Vector2.Normalize(road.Line[^1] - road.Line[^8]);
            _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Shoes, Tile(new Vector2(last.X, last.Y) + outward * 2f)));

            // Past its last stones the road goes on as trodden ground, over the edge.
            var end = road.Line[^1];
            outward = Vector2.Normalize(end);
            for (var s = 0.5f; s < _radius - 2 - end.Length(); s += 0.5f)
            for (var side = -1.5f; side <= 1.5f; side += 0.5f)
                Lay(Tile(end + outward * s + new Vector2(-outward.Y, outward.X) * side), WGCathedralCell.Verge);
        }

        PlaceLandmarks();
        foreach (var (tile, off) in _beside)
        {
            if (off <= RoadHalf)
                Lay(tile, WGCathedralCell.Road, over: true);
            else if (off <= RoadHalf + 1f)
                Lay(tile, WGCathedralCell.Verge);
        }

        foreach (var fitting in _plan.Fittings)
            Lay(fitting.Tile, WGCathedralCell.Verge);
    }

    /// <summary>Lays the first third of the road that repeats over the other two, so they are the same to the tile.</summary>
    private void Repeat(Vector2i third)
    {
        var along = Vector2.Normalize(new Vector2(third.X, third.Y));
        foreach (var (tile, off) in _beside.ToArray())
        {
            var s = Vector2.Dot(new Vector2(tile.X, tile.Y), along);
            if (s < LongRoadFrom || s >= LongRoadFrom + third.Length || MathF.Abs(tile.X * along.Y - tile.Y * along.X) > 5f)
                continue;

            _beside[tile + third] = off;
            _beside[tile + third * 2] = off;
        }
    }

    /// <summary>A chapel's yard: straight rows of stones, a path round the walls, and the way from its door to the road.</summary>
    private void LayChapelYards()
    {
        foreach (var chapel in _plan.Chapels)
        {
            LayChapelWay(chapel);
            const int half = ChapelSize / 2;
            for (var x = -ChapelYard; x <= ChapelYard; x++)
            for (var y = -ChapelYard; y <= ChapelYard; y++)
            {
                if (x * x + y * y > ChapelYard * ChapelYard || Math.Abs(x) <= half && Math.Abs(y) <= half)
                    continue;

                var tile = chapel.Centre + Turn(new Vector2i(x, y), chapel.Quarter);
                if (Math.Max(Math.Abs(x), Math.Abs(y)) == half + 1)
                    Lay(tile, WGCathedralCell.Path);
                else if (y % 3 == 0 && Hash(tile, 3) % 5 < 2 && !IsGrave(tile + Vector2i.Left) && !IsGrave(tile + Vector2i.Right) && Off(tile) > 5.5f)
                    Lay(tile, WGCathedralCell.YardGrave);
                else
                    Lay(tile, WGCathedralCell.Yard);
            }
        }
    }

    /// <summary>The forecourt before a chapel's door and the way to its road, round the shorter side if the door faces elsewhere.</summary>
    private void LayChapelWay(WGCathedralChapelSite chapel)
    {
        const int half = ChapelSize / 2, clear = half + 5;
        for (var x = -4; x <= 4; x++)
        for (var y = -half - 6; y < -half; y++)
        {
            Lay(chapel.Centre + Turn(new Vector2i(x, y), chapel.Quarter), WGCathedralCell.Path);
        }

        var door = new Vector2i(0, -clear);
        Vector2i east = new(clear, -clear), west = new(-clear, -clear);
        var way = new List<Vector2>();
        var length = float.MaxValue;
        foreach (var round in new[]
                 {
                     new[] { door }, new[] { door, east }, new[] { door, west }, new[] { door, east, new Vector2i(clear, clear) },
                     new[] { door, west, new Vector2i(-clear, clear) },
                 })
        {
            var points = round.Select(p => (Vector2) (chapel.Centre + Turn(p, chapel.Quarter))).ToList();
            points.Add(_middles.MinBy(p => (p - points[^1]).LengthSquared()));
            var walk = 0f;
            for (var i = 1; i < points.Count; i++)
            {
                walk += (points[i] - points[i - 1]).Length();
            }

            if (walk >= length || PassesWalls(points[^2], points[^1], chapel.Centre, half + 2))
                continue;

            (way, length) = (points, walk);
        }

        var lamp = LampSpacing - 4f;
        var side = 1;
        for (var i = 1; i < way.Count; i++)
        {
            var reach = (way[i] - way[i - 1]).Length();
            var along = (way[i] - way[i - 1]) / MathF.Max(reach, 0.01f);
            var across = new Vector2(-along.Y, along.X);
            for (var s = 0f; s <= reach; s += 0.5f, lamp -= 0.5f)
            {
                for (var off = -1f; off <= 1f; off += 0.5f)
                {
                    Lay(Tile(way[i - 1] + along * s + across * off), WGCathedralCell.Path);
                }

                var beside = Tile(way[i - 1] + along * s + across * 2.6f * side);
                if (lamp > 0f || Off(beside) < 8f || Laid(beside))
                    continue;

                _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Lamp, beside));
                Lay(beside, WGCathedralCell.Verge);
                (lamp, side) = (LampSpacing, -side);
            }
        }
    }

    /// <summary>Whether a straight way comes within some tiles of a chapel's middle, both ways at once.</summary>
    private static bool PassesWalls(Vector2 from, Vector2 to, Vector2i middle, int within)
    {
        var steps = (int) MathF.Ceiling((to - from).Length() * 2f);
        for (var i = 0; i <= steps; i++)
        {
            var off = from + (to - from) * i / Math.Max(steps, 1) - (Vector2) middle;
            if (MathF.Abs(off.X) <= within && MathF.Abs(off.Y) <= within)
                return true;
        }

        return false;
    }

    /// <summary>The footpath that joins the chapels.</summary>
    private void LayRound()
    {
        const int steps = 2880;
        for (var i = 0; i < steps; i++)
        {
            var p = RoundAt(MathF.Tau * i / steps);
            foreach (var step in new[] { Vector2.Zero, Vector2.Normalize(p) })
            {
                var tile = Tile(p + step);
                if (!InChapel(tile))
                    Lay(tile, WGCathedralCell.Path);
            }
        }
    }

    /// <summary>Where the Round lies at a bearing: as far out as the chapels on either side, eased between them.</summary>
    private Vector2 RoundAt(float angle)
    {
        var count = _plan.Chapels.Length;
        for (var k = 0; k < count; k++)
        {
            var from = _plan.Bearings[k];
            var span = Wrap(_plan.Bearings[(k + 1) % count] - from);
            var past = Wrap(angle - from);
            if (past > span)
                continue;

            var u = past / span;
            var near = _plan.Chapels[k].Centre.Length;
            var far = _plan.Chapels[(k + 1) % count].Centre.Length;
            return Way(angle) * (near + (far - near) * u * u * (3f - 2f * u));
        }

        return Way(angle) * _plan.Chapels[0].Centre.Length;
    }

    /// <summary>A way round the road that repeats: a footpath behind a hedge, joined to the road at both ends. Everybody who lives here goes by it.</summary>
    private void LayLongPath()
    {
        if (_plan.LongRoad is not { } road)
            return;

        var along = Vector2.Normalize(new Vector2(road.Third.X, road.Third.Y));
        _hedged = _random.Next(2) == 0 ? 1 : -1;
        var across = new Vector2(-along.Y, along.X) * _hedged;
        var (third, length) = (road.Third.Length, road.Third.Length * 3f);

        // Beside the stretch it is one third three times over, as the road is.
        for (var s = 0f; s < third; s += 0.25f)
        for (var n = 0; n < 3; n++)
        {
            Lay(Tile(At(s, HedgeOff)) + road.Third * n, WGCathedralCell.Hedge);
            LayBeside(At(s, PathOff), road.Third * n);
        }

        var line = _plan.Roads[road.Road].Line;
        var from = LongRoadFrom - RingRadius;
        var (leaves, joins) = (from - PathFrom, from + (int) length + PathTo);
        var round = Rounded(line[leaves], line[leaves + PathCorner], At(-PathCorner, PathOff), At(length + PathCorner, PathOff), line[joins - PathCorner], line[joins]);
        for (var i = 1; i < round.Count; i++)
        {
            if (Vector2.Dot(round[i], along) - LongRoadFrom is var s && s > 0.01f && s < length + 0.01f)
                continue;

            for (var part = 0f; part < 1f; part += 0.2f)
                LayBeside(round[i - 1] + (round[i] - round[i - 1]) * part, Vector2i.Zero);
        }

        _plan.Roads[road.Road].Walked = line[..leaves].Concat(round).Concat(line[(joins + 1)..]).ToArray();
        return;

        Vector2 At(float s, float off) => along * (LongRoadFrom + s) + across * off;

        // Every tile that somebody comes onto who walks a little to one side.
        void LayBeside(Vector2 at, Vector2i by)
        {
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
            {
                var tile = Tile(at) + new Vector2i(x, y);
                if (((Vector2) tile - at).LengthSquared() <= PathHalf * PathHalf)
                    Lay(tile + by, WGCathedralCell.Path);
            }
        }
    }

    /// <summary>A way from corner to corner, a point to about a tile, with each corner taken off.</summary>
    private static List<Vector2> Rounded(params Vector2[] corners)
    {
        var way = new List<Vector2> { corners[0] };
        for (var i = 1; i < corners.Length; i++)
        {
            var corner = corners[i];
            var into = i == corners.Length - 1 ? corner : corner + Vector2.Normalize(corners[i - 1] - corner) * PathCorner;
            var from = way[^1];
            var parts = (int) MathF.Ceiling((into - from).Length() - 0.05f);
            for (var n = 1; n <= parts; n++)
            {
                way.Add(from + (into - from) * n / parts);
            }

            if (i == corners.Length - 1)
                break;

            var away = corner + Vector2.Normalize(corners[i + 1] - corner) * PathCorner;
            for (var n = 1; n <= 5; n++)
            {
                var t = n / 5f;
                way.Add(into * (1f - t) * (1f - t) + corner * 2f * t * (1f - t) + away * t * t);
            }
        }

        return way;
    }

    /// <summary>What whoever runs on the road that repeats comes past again: a stone by one lamp of each third, and a cart with a wheel off by the other.</summary>
    private void PlaceLandmarks()
    {
        if (_plan.LongRoad is not { } road)
            return;

        var along = Vector2.Normalize(new Vector2(road.Third.X, road.Third.Y));
        var across = new Vector2(-along.Y, along.X);
        var stone = Tile(along * (LongRoadFrom + road.Third.Length * 0.25f + 2f) + across * 4.2f);
        var cart = Tile(along * (LongRoadFrom + road.Third.Length * 0.75f - 3f) - across * 3.4f);
        for (var n = 0; n < 3; n++)
        {
            _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Stone, stone + road.Third * n));
            _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Cart, cart + road.Third * n));
        }
    }

    /// <summary>Tiles to the stretch of road that repeats, or a great many if there is none.</summary>
    private float OffLongRoad(Vector2 at)
    {
        if (_plan.LongRoad is not { } road)
            return float.MaxValue;

        var along = Vector2.Normalize(new Vector2(road.Third.X, road.Third.Y));
        var s = Math.Clamp(Vector2.Dot(at, along), LongRoadFrom, LongRoadFrom + road.Third.Length * 3f);
        return (at - along * s).Length();
    }

    /// <summary>
    /// Whether something that is only there once would be seen from the stretch that repeats. On its open side that is as far
    /// as anybody sees who runs along the edge of it, on the other as far as the footpath.
    /// </summary>
    private bool ByLongRoad(Vector2 middle, Vector2 half = default)
    {
        const float open = WGLongRoad.Sight + 1f, hedged = 18f, ends = 18f;
        if (_plan.LongRoad is not { } road)
            return false;

        var along = Vector2.Normalize(new Vector2(road.Third.X, road.Third.Y));
        var across = new Vector2(-along.Y, along.X) * _hedged;
        var (s, off) = (Vector2.Dot(middle, along) - LongRoadFrom, Vector2.Dot(middle, across));
        var (reach, wide) = (Vector2.Dot(half, Vector2.Abs(along)), Vector2.Dot(half, Vector2.Abs(across)));
        return s + reach > -ends && s - reach < road.Third.Length * 3f + ends && off + wide > -open && off - wide < hedged;
    }

    private void LayClose()
    {
        for (var x = -CloseRadius; x <= CloseRadius; x++)
        for (var y = -CloseRadius; y <= CloseRadius; y++)
        {
            var tile = new Vector2i(x, y);
            if (x * x + y * y <= CloseRadius * CloseRadius && !Inside(_plan.Church, tile))
                Lay(tile, WGCathedralCell.Close);
        }
    }

    /// <summary>Two rows of graves down both sides of every road, straight, with uneven spaces and now and then a gap. One in eight is open.</summary>
    private void LayGraves()
    {
        var pairs = _plan.Roads.Length / 2;
        for (var k = 0; k < pairs; k++)
        {
            var road = _plan.Roads[k];
            var third = _plan.LongRoad is { } repeat && repeat.Road == k ? repeat.Third : (Vector2i?) null;
            var from = third != null ? LongRoadFrom - RingRadius : int.MaxValue;
            var to = third is { } v ? from + (int) MathF.Ceiling(v.Length * 3f) : int.MaxValue;
            foreach (var side in new[] { 1, -1 })
            foreach (var off in new[] { 5.6f, 8.2f })
            {
                var i = CloseRadius - RingRadius + 4f;
                var run = _random.Next(8, 20);
                while (i < road.Line.Length - 4)
                {
                    var index = (int) i;
                    if (index < from || index > to)
                        LayGravePair(Tile(road.Line[index] + Across(road.Line, index) * off * side));

                    i += Next(2.2f, 3.8f);
                    if (--run > 0)
                        continue;

                    i += Next(6f, 12f);
                    run = _random.Next(8, 20);
                }

                if (third is not { } step)
                    continue;

                // One third, three times over.
                for (var s = 1f; s < step.Length - 1f; s += Next(2.2f, 3.8f))
                {
                    var p = Tile(road.Line[from] + Vector2.Normalize(new Vector2(step.X, step.Y)) * s + Across(road.Line, from) * off * side);
                    if (Enumerable.Range(0, 3).Any(n => Laid(p + step * n) || Laid(-p - step * n)))
                        continue;

                    for (var n = 0; n < 3; n++)
                        LayGravePair(p + step * n, p);
                }
            }
        }
    }

    /// <summary>A grave, and its other across the world.</summary>
    private void LayGravePair(Vector2i tile, Vector2i? kin = null)
    {
        var kind = Hash(kin ?? tile, 11) % 8 == 0 ? WGCathedralCell.OpenGrave : WGCathedralCell.Grave;
        if (Laid(tile) || Laid(-tile))
            return;

        Lay(tile, kind);
        Lay(-tile, kind);
    }

    /// <summary>Dead woods round the edge of the world, and copses here and there within.</summary>
    private void LayWoods()
    {
        const int spacing = 3;
        var edge = _radius * 0.81f;
        var cells = _radius / spacing;
        for (var gx = -cells; gx <= cells; gx++)
        for (var gy = -cells; gy <= cells; gy++)
        {
            var hash = Hash(new Vector2i(gx, gy), 23);
            var tile = new Vector2i(gx * spacing + (int) (hash % 3), gy * spacing + (int) (hash / 3 % 3));
            var r = tile.Length;
            if (r < CloseRadius + 6 || r > _radius - 3 || Laid(tile))
                continue;

            var thick = r > edge
                ? 0.3f + 0.55f * Math.Clamp((r - edge) / 25f, 0f, 1f)
                : Lumps(new Vector2(tile.X, tile.Y) / 26f) > 0.7f ? 0.5f : 0f;
            if (hash / 9 % 1000 >= thick * 1000f || Off(tile) < 8f || ByLongRoad(tile) || Crowded(tile, 2))
                continue;

            Lay(tile, hash % 7 < 3 ? WGCathedralCell.Tree : WGCathedralCell.Sapling);
        }
    }

    /// <summary>Whether a place of the plan's lies within a margin of a tile.</summary>
    private bool Crowded(Vector2i tile, float margin)
    {
        var at = new Vector2(tile.X, tile.Y);
        foreach (var box in _taken)
        {
            if (box.Enlarged(margin).Contains(at))
                return true;
        }

        return false;
    }

    /// <summary>Lays a cell; what is there already stays unless told otherwise. The church is never laid over.</summary>
    private void Lay(Vector2i tile, WGCathedralCell cell, bool over = false)
    {
        if (Inside(_plan.Church, tile) || tile.LengthSquared > (_radius - 2) * (_radius - 2))
            return;

        if (over)
            _plan.Cells[tile] = cell;
        else
            _plan.Cells.TryAdd(tile, cell);
    }

    private bool Laid(Vector2i tile)
    {
        return _plan.Cells.ContainsKey(tile) || InChapel(tile);
    }

    private bool InChapel(Vector2i tile)
    {
        foreach (var chapel in _plan.Chapels)
        {
            var off = tile - chapel.Centre;
            if (Math.Abs(off.X) <= ChapelSize / 2 && Math.Abs(off.Y) <= ChapelSize / 2)
                return true;
        }

        return false;
    }

    /// <summary>Tiles to the middle of the nearest road, roughly.</summary>
    private float Off(Vector2i tile)
    {
        if (_beside.TryGetValue(tile, out var near))
            return near;

        var best = float.MaxValue;
        var at = new Vector2(tile.X, tile.Y);
        foreach (var p in _middles)
            best = Math.Min(best, (p - at).LengthSquared());

        return MathF.Sqrt(best);
    }

    /// <summary>The way to the left of a road at a point of its middle.</summary>
    private static Vector2 Across(Vector2[] line, int i)
    {
        var along = Vector2.Normalize(line[Math.Min(line.Length - 1, i + 1)] - line[Math.Max(0, i - 1)]);
        return new Vector2(-along.Y, along.X);
    }

    private static Vector2i Tile(Vector2 p)
    {
        return new Vector2i((int) MathF.Round(p.X), (int) MathF.Round(p.Y));
    }

    /// <summary>A box of tiles round a middle one: its right and top edges are not in it.</summary>
    private static Box2i Around(Vector2i middle, int width, int height)
    {
        var corner = middle - new Vector2i(width / 2, height / 2);
        return new Box2i(corner, corner + new Vector2i(width, height));
    }

    private static Box2 Around(Vector2 middle, float width, float height)
    {
        return new Box2(middle - new Vector2(width, height) / 2f, middle + new Vector2(width, height) / 2f);
    }

    private static bool Inside(Box2i box, Vector2i tile)
    {
        return tile.X >= box.Left && tile.X < box.Right && tile.Y >= box.Bottom && tile.Y < box.Top;
    }

    /// <summary>The way an angle points. Every system has to draw the same land from a number, and the maths of floats differs in its last digit between Windows and Linux.</summary>
    public static Vector2 Way(float angle) => new(Cos(angle), Sin(angle));

    private static float Cos(float angle) => (float) Math.Cos(angle);
    private static float Sin(float angle) => (float) Math.Sin(angle);
    private static float Atan2(float y, float x) => (float) Math.Atan2(y, x);

    private static float Wrap(float angle)
    {
        angle %= MathF.Tau;
        return angle < 0f ? angle + MathF.Tau : angle;
    }

    private float Next(float from, float to)
    {
        return from + (to - from) * _random.NextSingle();
    }

    /// <summary>A number for a tile that doesn't depend on the order things were planned in.</summary>
    private uint Hash(Vector2i tile, uint salt)
    {
        var hash = unchecked((uint) tile.X * 73856093u ^ (uint) tile.Y * 19349663u ^ (uint) _seed * 83492791u ^ salt * 2654435761u);
        hash ^= hash >> 13;
        hash = unchecked(hash * 1274126177u);
        return hash ^ hash >> 16;
    }

    /// <summary>Smooth lumps, 0 to 1, a unit apart.</summary>
    private float Lumps(Vector2 p)
    {
        var cell = new Vector2i((int) MathF.Floor(p.X), (int) MathF.Floor(p.Y));
        var f = p - new Vector2(cell.X, cell.Y);
        f = f * f * (new Vector2(3f) - 2f * f);

        float At(int x, int y) => Hash(cell + new Vector2i(x, y), 41) % 1000 / 1000f;
        var low = At(0, 0) + (At(1, 0) - At(0, 0)) * f.X;
        var high = At(0, 1) + (At(1, 1) - At(0, 1)) * f.X;
        return low + (high - low) * f.Y;
    }
}
