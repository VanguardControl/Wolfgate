using Content.Shared._WG.Cathedral.Land;
using System.Linq;
using System.Numerics;

namespace Content.Server._WG.Cathedral.Land;

public sealed partial class WGCathedralPlanner
{
    /// <summary>How often a place is tried before its field goes without.</summary>
    private const int Tries = 200;

    /// <summary>Tiles along a road before its first scene, between a road's middle and a scene, and between two scenes.</summary>
    private const int ScenesFrom = 12, ScenesApart = 40;
    private const float SceneOff = 5.6f;

    /// <summary>The six fields between the roads, by the bearings of the roads on either side.</summary>
    private (float From, float To)[] _fields = Array.Empty<(float, float)>();

    /// <summary>The maps of each kind of place that haven't been used since the last time all of them had.</summary>
    private readonly Dictionary<WGCathedralSiteKind, List<WGCathedralBuildingPrototype>> _unused = new();

    /// <summary>Every place in the fields, the largest first, or they don't fit.</summary>
    private void PlaceSites()
    {
        var count = _bearings.Length;
        _fields = new (float, float)[count];
        for (var k = 0; k < count; k++)
            _fields[k] = (_bearings[k], _bearings[k] + Wrap(_bearings[(k + 1) % count] - _bearings[k]));

        if (!_full)
        {
            PlaceMap(WGCathedralSiteKind.Yard, 0, 78, _radius - 26);
            Place(WGCathedralSiteKind.Landing, 1, 86, _radius - 28, 40, 40);
            return;
        }

        var parity = _random.Next(2);
        var villages = Enumerable.Range(0, count).Where(k => k % 2 == parity).ToArray();
        var lone = Enumerable.Range(0, count).Where(k => k % 2 != parity).ToArray();
        // A village, and the lone well that is the other end of its own, straight across the world.
        foreach (var k in villages)
            PlaceMap(WGCathedralSiteKind.Village, k, Share(165), Share(245), well: true);

        _random.Shuffle(lone);
        Place(WGCathedralSiteKind.Mirror, lone[0], Share(150), Share(285), 60, 60);
        Place(WGCathedralSiteKind.Marsh, lone[1], Share(130), Share(250), 60, 60, round: false);
        Place(WGCathedralSiteKind.Candles, lone[2], Share(120), Share(270), 40, 40);

        // Beside the marsh, and never beside the Cells.
        var cells = Array.FindIndex(_plan.Chapels, chapel => chapel.Kind == WGCathedralChapelKind.Cells);
        var beside = new[] { (lone[1] + count - 1) % count, (lone[1] + 1) % count };
        var torn = beside.FirstOrDefault(k => k != cells && k != (cells + count - 1) % count, (cells + 2) % count);
        PlaceMap(WGCathedralSiteKind.Torn, torn, Share(285), Share(298));

        for (var k = 0; k < count; k++)
        {
            PlaceMap(WGCathedralSiteKind.Yard, k, Share(110), Share(160));
            Place(WGCathedralSiteKind.Landing, k, Share(248), Share(285), 40, 40);
        }
    }

    /// <summary>One of the maps of a kind of place, each as often as any other.</summary>
    private WGCathedralBuildingPrototype? NextMap(WGCathedralSiteKind kind)
    {
        if (!_maps.Places.TryGetValue(kind, out var maps) || maps.Length == 0)
            return null;

        if (!_unused.TryGetValue(kind, out var unused))
            _unused[kind] = unused = new List<WGCathedralBuildingPrototype>();
        if (unused.Count == 0)
            unused.AddRange(maps);

        var map = unused[_random.Next(unused.Count)];
        unused.Remove(map);
        return map;
    }

    /// <summary>A place with a map of its own, its way in toward the nearest road.</summary>
    private void PlaceMap(WGCathedralSiteKind kind, int field, float from, float to, bool well = false)
    {
        if (NextMap(kind) is not { } map)
            return;

        for (var i = 0; i < Tries; i++)
        {
            var at = InField(field, from, to);
            var middle = new Vector2(at.X, at.Y);
            var quarter = map.Turns ? Quarter(_middles.Where(p => OffLongRoad(p) > 6f).MinBy(p => (p - middle).LengthSquared()) - middle) : 0;
            var size = Turned(map.Size, quarter);
            if (!Fits(at, size.X, size.Y) || well && !Fits(-at, 9, 9))
                continue;

            Claim(kind, field, at, size.X, size.Y, map, quarter);
            if (well)
                Claim(WGCathedralSiteKind.Well, (field + _fields.Length / 2) % _fields.Length, -at, 9, 9);
            return;
        }

        // Somewhere else may have room for it.
        _unused[kind].Add(map);
    }

    private void Place(WGCathedralSiteKind kind, int field, float from, float to, int width, int height, bool round = true)
    {
        for (var i = 0; i < Tries; i++)
        {
            var at = InField(field, from, to);
            if (!Fits(at, width, height, round))
                continue;

            Claim(kind, field, at, width, height);
            return;
        }
    }

    private void Claim(WGCathedralSiteKind kind, int field, Vector2i at, int width, int height, WGCathedralBuildingPrototype? map = null, int quarter = 0)
    {
        _plan.Sites.Add(new WGCathedralSite(kind, field, Around(at, width, height), at, map, quarter));
        _taken.Add(Around(new Vector2(at.X, at.Y), width, height));
    }

    private float Share(float tiles)
    {
        return tiles / 320f * _radius;
    }

    private Vector2i InField(int field, float from, float to)
    {
        return Tile(Way(Next(_fields[field].From + 0.12f, _fields[field].To - 0.12f)) * Next(from, to));
    }

    /// <summary>Whether a box keeps off the edge, the close, the roads, the Round and everything placed before it.</summary>
    private bool Fits(Vector2i at, int width, int height, bool round = true)
    {
        var middle = new Vector2(at.X, at.Y);
        var half = new Vector2(width, height) / 2f;
        var far = Vector2.Abs(middle) + half;
        var near = Vector2.Max(Vector2.Zero, Vector2.Abs(middle) - half);
        if (far.Length() > _radius - 8 || near.Length() < CloseRadius + 2)
            return false;

        var box = new Box2(middle - half, middle + half);
        if (_taken.Any(taken => taken.Enlarged(4f).Intersects(box)))
            return false;

        var wide = box.Enlarged(5f);
        if (_middles.Any(p => wide.Contains(p)))
            return false;

        if (ByLongRoad(middle, half))
            return false;

        if (!round)
            return true;

        var off = box.Enlarged(3f);
        for (var i = 0; i < 720; i++)
        {
            if (off.Contains(RoundAt(MathF.Tau * i / 720f)))
                return false;
        }

        return true;
    }

    private IEnumerable<WGCathedralSite> Sites(WGCathedralSiteKind kind)
    {
        return _plan.Sites.Where(site => site.Kind == kind);
    }

    /// <summary>A blot of black water with a reedy edge, planks where the Round crosses it, and a hut in it.</summary>
    private void LayMarsh()
    {
        foreach (var site in Sites(WGCathedralSiteKind.Marsh).ToList())
        {
            for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
            for (var y = site.Bounds.Bottom; y < site.Bounds.Top; y++)
            {
                var tile = new Vector2i(x, y);
                var off = tile - site.Heart;
                var shore = 22f + 8f * Lumps(new Vector2(x, y) / 9f);
                var r = off.Length;
                if (r > shore || Off(tile) < 6f)
                    continue;

                if (_plan.Cells.GetValueOrDefault(tile) == WGCathedralCell.Path && _plan.Cells.ContainsKey(tile))
                    Lay(tile, WGCathedralCell.Bridge, over: true);
                else if (r > shore - 3f || Lumps(new Vector2(x, y) / 5f) > 0.66f)
                    Lay(tile, Hash(tile, 5) % 3 == 0 ? WGCathedralCell.Reeds : WGCathedralCell.Marsh);
                else
                    Lay(tile, WGCathedralCell.Marsh);
            }

            PlaceHut(site);
        }
    }

    /// <summary>The hut, as near the middle of the marsh as there is water all round it.</summary>
    private void PlaceHut(WGCathedralSite marsh)
    {
        if (!_maps.Places.TryGetValue(WGCathedralSiteKind.Hut, out var maps) || maps.Length == 0)
            return;

        var size = maps[0].Size;
        var spots = new List<Vector2i>();
        for (var x = -12; x <= 12; x++)
        for (var y = -12; y <= 12; y++)
            spots.Add(marsh.Heart + new Vector2i(x, y));

        foreach (var spot in spots.OrderBy(spot => (spot - marsh.Heart).LengthSquared))
        {
            if (!IsWater(Around(spot, size.X + 2, size.Y + 2)))
                continue;

            _plan.Sites.Add(new WGCathedralSite(WGCathedralSiteKind.Hut, marsh.Field, Around(spot, size.X, size.Y), spot, maps[0]));
            return;
        }
    }

    private bool IsWater(Box2i box)
    {
        for (var x = box.Left; x < box.Right; x++)
        for (var y = box.Bottom; y < box.Top; y++)
        {
            if (!_plan.Cells.TryGetValue(new Vector2i(x, y), out var cell) || cell is not (WGCathedralCell.Marsh or WGCathedralCell.Reeds))
                return false;
        }

        return true;
    }

    /// <summary>Lanes from places to the nearest road, two tiles wide with hedges. Two in three have a blind corner.</summary>
    private void LayLanes()
    {
        foreach (var site in _plan.Sites)
        {
            if (site.Kind is not (WGCathedralSiteKind.Village or WGCathedralSiteKind.Yard or WGCathedralSiteKind.Candles or WGCathedralSiteKind.Mirror))
                continue;

            // Out of a place with a map there is one way, by the middle of the side that is turned to the road.
            var away = site.Map != null ? Turn(Vector2i.Down, site.Quarter) : Vector2i.Zero;
            var start = site.Map is { } map ? site.Heart + away * (map.Size.Y / 2 + 1) : site.Heart;
            var heart = new Vector2(start.X, start.Y);
            var roads = _middles.Where(p => OffLongRoad(p) > 6f).OrderBy(p => (p - heart).LengthSquared()).ToList();
            var way = new List<Vector2i>();
            for (var i = 0; i < roads.Count && way.Count == 0; i += 4)
            {
                var end = Tile(roads[i]);
                if (site.Map != null && Vector2.Dot(roads[i] - heart, new Vector2(away.X, away.Y)) <= 2f)
                    continue;

                var corners = new List<Vector2i?>();
                if (away.X == 0)
                    corners.Add(new Vector2i(start.X, end.Y));
                if (away.Y == 0)
                    corners.Add(new Vector2i(end.X, start.Y));
                corners.Insert(_random.Next(3) == 0 ? 0 : corners.Count, null);
                foreach (var corner in corners)
                {
                    var tiles = Way(start, corner, end);
                    if (!Clear(site, tiles))
                        continue;

                    way = tiles;
                    break;
                }
            }

            LayLane(site, way);
        }
    }

    /// <summary>The tiles of a way of two legs, or of one if it has no corner.</summary>
    private static List<Vector2i> Way(Vector2i from, Vector2i? corner, Vector2i to)
    {
        var tiles = new List<Vector2i>();
        var at = from;
        foreach (var next in corner is { } c ? new[] { c, to } : new[] { to })
        {
            var leg = next - at;
            var steps = Math.Max(Math.Abs(leg.X), Math.Abs(leg.Y)) * 2;
            for (var i = 0; i <= steps; i++)
                tiles.Add(Tile(new Vector2(at.X, at.Y) + new Vector2(leg.X, leg.Y) * (steps == 0 ? 0f : i / (float) steps)));
            at = next;
        }

        return tiles.Distinct().ToList();
    }

    /// <summary>Whether a way touches nothing that was placed but the place it leads from.</summary>
    private bool Clear(WGCathedralSite site, List<Vector2i> way)
    {
        foreach (var tile in way)
        {
            if (Inside(site.Bounds, tile))
                continue;

            var at = new Vector2(tile.X, tile.Y);
            foreach (var box in _taken)
            {
                if (!box.Contains(new Vector2(site.Heart.X, site.Heart.Y)) && box.Enlarged(3f).Contains(at))
                    return false;
            }

            // It is two tiles wide and has a hedge.
            if (ByLongRoad(at, new Vector2(2f, 2f)) || tile.Length < CloseRadius + 3)
                return false;
        }

        return true;
    }

    private void LayLane(WGCathedralSite site, List<Vector2i> way)
    {
        var lane = new HashSet<Vector2i>();
        foreach (var tile in way)
        {
            foreach (var step in new[] { Vector2i.Zero, Vector2i.Up, Vector2i.Right, Vector2i.One })
                lane.Add(tile + step);
        }

        foreach (var tile in lane)
            Lay(tile, WGCathedralCell.Path);

        foreach (var tile in lane)
        {
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var beside = tile + new Vector2i(x, y);
                // It stops short of the road, the place itself and whatever crosses it.
                if (lane.Contains(beside) || Inside(site.Bounds.Enlarged(2), beside) || Off(beside) < 10f || CrossesPath(beside, lane))
                    continue;

                Lay(beside, WGCathedralCell.Hedge);
            }
        }
    }

    /// <summary>Whether a path that isn't this lane passes within two tiles.</summary>
    private bool CrossesPath(Vector2i tile, HashSet<Vector2i> lane)
    {
        for (var x = -2; x <= 2; x++)
        for (var y = -2; y <= 2; y++)
        {
            var near = tile + new Vector2i(x, y);
            if (!lane.Contains(near) && _plan.Cells.TryGetValue(near, out var cell) && cell is WGCathedralCell.Path or WGCathedralCell.Walk)
                return true;
        }

        return false;
    }

    /// <summary>The scenes, each once, wherever along the roads there is room: off the verge, turned to whoever passes, and never two to a screen.</summary>
    private void PlaceScenes()
    {
        if (!_maps.Places.TryGetValue(WGCathedralSiteKind.Scene, out var scenes))
            return;

        var order = scenes.ToArray();
        _random.Shuffle(order);
        var first = _random.Next(_plan.Roads.Length);
        var stood = new List<Vector2i>();
        for (var n = 0; n < order.Length; n++)
        {
            var road = _plan.Roads[(first + n) % _plan.Roads.Length];
            for (var i = 0; i < Tries; i++)
            {
                var along = _random.Next(ScenesFrom, road.Line.Length - 8);
                var across = Across(road.Line, along) * (_random.Next(2) == 0 ? 1f : -1f);
                // One that isn't turned is seen from the south, and stands to the north of its road.
                if (!order[n].Turns && across.Y < 0f)
                    across = -across;

                var quarter = order[n].Turns ? Quarter(-across) : 0;
                var size = Turned(order[n].Size, quarter);
                var away = size.X / 2f * MathF.Abs(across.X) + size.Y / 2f * MathF.Abs(across.Y) + SceneOff;
                var at = Tile(road.Line[along] + across * away);
                if (stood.Any(other => (other - at).Length < ScenesApart) || !Fits(at, size.X, size.Y) || !Bare(Around(at, size.X, size.Y).Enlarged(1)))
                    continue;

                stood.Add(at);
                Claim(WGCathedralSiteKind.Scene, road.Index, at, size.X, size.Y, order[n], quarter);
                if (order[n].Homes.Count > 0)
                    Tread(at + Turn(Vector2i.Down, quarter) * (order[n].Size.Y / 2 + 1), road.Line[along]);
                break;
            }
        }
    }

    /// <summary>Heaps of shoes to either side of the middle one, across and down, and how far apart they are.</summary>
    private const int ShoesWide = 1, ShoesDeep = 2, ShoesAcross = 3, ShoesDown = 2;

    /// <summary>The shoes of everybody who went in before them, beside the road where a landing field's crews come onto it.</summary>
    private void LayShoes()
    {
        if (!_full)
            return;

        const int wide = (ShoesWide * 2 + 1) * ShoesAcross, deep = (ShoesDeep * 2 + 1) * ShoesDown + 1;
        foreach (var field in Sites(WGCathedralSiteKind.Landing).ToList())
        {
            var heart = new Vector2(field.Heart.X, field.Heart.Y);
            var road = _plan.Roads.MinBy(road => road.Lamps.Min(lamp => (lamp - field.Heart).LengthSquared))!;
            // Where there is no room by the lamp they come to, by the next that they pass on the way to the church.
            for (var n = Array.IndexOf(road.Lamps, road.Lamps.MinBy(lamp => (lamp - field.Heart).LengthSquared)); n >= 0; n--)
            {
                var lamp = new Vector2(road.Lamps[n].X, road.Lamps[n].Y);
                var along = Enumerable.Range(0, road.Line.Length).MinBy(i => (road.Line[i] - lamp).LengthSquared());
                var aside = Across(road.Line, along);
                if (Vector2.Dot(aside, heart - road.Line[along]) < 0f)
                    aside = -aside;

                var middle = Tile(road.Line[along] + aside * (MathF.Abs(aside.X) * wide / 2f + MathF.Abs(aside.Y) * deep / 2f + 5f));
                var box = Around(middle, wide, deep);
                if (!Trodden(box))
                    continue;

                _taken.Add(Around(new Vector2(middle.X, middle.Y), wide, deep));
                for (var x = box.Left; x < box.Right; x++)
                for (var y = box.Bottom; y < box.Top; y++)
                    Lay(new Vector2i(x, y), WGCathedralCell.Verge);

                for (var x = -ShoesWide; x <= ShoesWide; x++)
                for (var y = -ShoesDeep; y <= ShoesDeep; y++)
                    _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Shoes, middle + new Vector2i(x * ShoesAcross, y * ShoesDown)));
                break;
            }
        }
    }

    /// <summary>Whether there is nothing in a box but what has been trodden bare beside a road.</summary>
    private bool Trodden(Box2i box)
    {
        var room = new Box2(box.Left, box.Bottom, box.Right, box.Top);
        if (_taken.Any(taken => taken.Intersects(room)))
            return false;

        for (var x = box.Left; x < box.Right; x++)
        for (var y = box.Bottom; y < box.Top; y++)
        {
            if (_plan.Cells.TryGetValue(new Vector2i(x, y), out var cell) && cell != WGCathedralCell.Verge)
                return false;
        }

        return true;
    }

    /// <summary>The way to a scene that people come to, a tile wide: from before it to the road.</summary>
    private void Tread(Vector2i from, Vector2 road)
    {
        var to = Tile(road);
        for (var at = from; at != to;)
        {
            Lay(at, WGCathedralCell.Path);
            var left = to - at;
            // Never over a corner, since nobody walks through one.
            at += Math.Abs(left.X) > Math.Abs(left.Y) ? new Vector2i(Math.Sign(left.X), 0) : new Vector2i(0, Math.Sign(left.Y));
        }
    }

    /// <summary>Whether nothing has been laid in a box yet.</summary>
    private bool Bare(Box2i box)
    {
        for (var x = box.Left; x < box.Right; x++)
        for (var y = box.Bottom; y < box.Top; y++)
        {
            if (_plan.Cells.ContainsKey(new Vector2i(x, y)))
                return false;
        }

        return true;
    }

    /// <summary>Places with maps of their own. The plan knows only their box and where people walk in it.</summary>
    private void LayPlaces()
    {
        foreach (var site in _plan.Sites)
        {
            if (site.Kind == WGCathedralSiteKind.Village)
                _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Well, site.Heart));
            else if (site.Kind == WGCathedralSiteKind.Well)
                LayWell(site.Heart);

            if (site.Map is not { } map)
                continue;

            for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
            for (var y = site.Bounds.Bottom; y < site.Bounds.Top; y++)
                Lay(new Vector2i(x, y), WGCathedralCell.Built, over: true);

            foreach (var walk in map.Walks)
            {
                for (var x = walk.Left; x <= walk.Right; x++)
                for (var y = walk.Bottom; y <= walk.Top; y++)
                    Lay(site.Heart + Turn(new Vector2i(x, y), site.Quarter), WGCathedralCell.Walk, over: true);
            }
        }
    }

    /// <summary>A well on bare ground.</summary>
    private void LayWell(Vector2i heart)
    {
        for (var x = -3; x <= 3; x++)
        for (var y = -3; y <= 3; y++)
        {
            if (x * x + y * y <= 11)
                Lay(heart + new Vector2i(x, y), WGCathedralCell.Path);
        }

        _plan.Fittings.Add(new WGCathedralFittingSite(WGCathedralFitting.Well, heart));
    }

    private bool IsGrave(Vector2i tile)
    {
        return _plan.Cells.TryGetValue(tile, out var cell) && cell is WGCathedralCell.YardGrave or WGCathedralCell.OpenGrave;
    }

    /// <summary>A stair to the crypts: a hole in the ground, and firm ground beside it to come out on.</summary>
    private void LayStair(Vector2i tile, Vector2i way)
    {
        if (!Inside(_plan.Church, tile) && !InChapel(tile))
        {
            Lay(tile, WGCathedralCell.Hole, over: true);
            Lay(tile + way, WGCathedralCell.Walk, over: true);
        }

        _plan.WaysDown.Add(new WGCathedralStair(tile, tile + way));
    }

    /// <summary>The apron of the Mirror Dock and the ground of the Field of Candles.</summary>
    private void LayStrangePlaces()
    {
        foreach (var site in _plan.Sites)
        {
            if (site.Kind is not (WGCathedralSiteKind.Mirror or WGCathedralSiteKind.Candles))
                continue;

            var apron = site.Kind == WGCathedralSiteKind.Mirror;
            for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
            for (var y = site.Bounds.Bottom; y < site.Bounds.Top; y++)
            {
                var tile = new Vector2i(x, y);
                var reach = site.Bounds.Width / 2f - 1f - (apron ? 5f : 3f) * Lumps(new Vector2(x, y) / 11f);
                if ((tile - site.Heart).Length <= reach)
                    Lay(tile, apron ? WGCathedralCell.Mirror : WGCathedralCell.Candles, over: apron);
            }
        }
    }
}
