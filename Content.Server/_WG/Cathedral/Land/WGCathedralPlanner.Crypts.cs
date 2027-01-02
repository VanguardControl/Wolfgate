using Content.Shared._WG.Cathedral.Land;
using System.Linq;
using System.Numerics;

namespace Content.Server._WG.Cathedral.Land;

public sealed partial class WGCathedralPlanner
{
    /// <summary>Half the width of the round room, under the crossing.</summary>
    private const float RoundHalf = 4.6f;

    /// <summary>Tiles a passage keeps from the rooms it doesn't lead to.</summary>
    private const float Berth = 3f;

    /// <summary>Tiles of rock round the room that no passage leads to.</summary>
    private const int Rock = 8;

    /// <summary>Where a passage begins: the tile before a room's way out, and which way that faces.</summary>
    private readonly record struct Mouth(Vector2i Tile, Vector2i Out, Vector2i Stair);

    /// <summary>Plans the crypts: a passage from each chapel to the middle, side rooms, one cross passage and a vault under each graveyard.</summary>
    private void LayCrypts()
    {
        _plan.RoundRoom = Crossing;
        var room = new Vector2(Crossing.X, Crossing.Y);
        for (var x = -5; x <= 5; x++)
        for (var y = -5; y <= 5; y++)
        {
            if (x * x + y * y <= RoundHalf * RoundHalf)
                _plan.Crypts[Crossing + new Vector2i(x, y)] = WGCathedralCell.Round;
        }

        // The rooms at the feet of the stairs first: every passage goes round them.
        var church = Foot(_maps.Church, Vector2i.Zero, 0, room);
        var chapels = new List<Mouth>();
        foreach (var chapel in _plan.Chapels)
        {
            if (Foot(_maps.Chapels[chapel.Kind], chapel.Centre, chapel.Quarter, room) is { } mouth)
                chapels.Add(mouth);
        }

        var vaults = new List<Mouth>();
        foreach (var site in _plan.Sites)
        {
            if (site.Map is not { } map)
                continue;

            // Toward the church is toward the nearest passage, or near enough.
            if (Foot(map, site.Heart, site.Quarter, room) is { } mouth)
                vaults.Add(mouth);
        }

        if (church is { } way)
        {
            // Up to the church, by the east transept.
            var bend = new Vector2(way.Tile.X / 2f, way.Tile.Y);
            Dig(new Vector2(way.Tile.X, way.Tile.Y), bend, 1);
            Dig(bend, new Vector2(bend.X, room.Y), 1);
            Dig(new Vector2(bend.X, room.Y), room, 1);
        }

        var passages = new List<List<Vector2>>();
        foreach (var mouth in chapels)
        {
            var points = Passage(mouth, room);
            passages.Add(points);
            for (var i = 0; i + 1 < points.Count; i++)
                Dig(points[i], points[i + 1], 1);
        }

        // One way round.
        if (passages.Count > 2)
        {
            var first = _random.Next(passages.Count);
            for (var i = 0; i < passages.Count * 5; i++)
            {
                var k = (first + i) % passages.Count;
                var share = 0.45f + 0.05f * (i / passages.Count);
                var (from, to) = (Along(passages[k], share), Along(passages[(k + 1) % passages.Count], share));
                if (Barred(from, to))
                    continue;

                Dig(from, to, 1);
                break;
            }
        }

        var stops = passages.SelectMany(points => Enumerable.Range(2, 17).Select(i => Along(points, i / 20f))).ToList();
        foreach (var vault in vaults)
            DigVault(vault, stops);

        foreach (var points in passages)
            LayCells(points);

        LayOneRoom();
        LayCryptWalls();
    }

    /// <summary>The room behind the doors of the villages, where nobody could dig their way to it by chance.</summary>
    private void LayOneRoom()
    {
        if (!Sites(WGCathedralSiteKind.Village).Any(village => village.Map != null) || NextMap(WGCathedralSiteKind.OneRoom) is not { } map)
            return;

        for (var tries = 0; tries < 400; tries++)
        {
            var heart = Tile(Way(Next(0f, MathF.Tau)) * Next(CloseRadius * 0.5f, _plan.Radius - 24f));
            var quarter = _random.Next(4);
            var size = Turned(map.Size, quarter);
            var box = Around(heart, size.X, size.Y).Enlarged(Rock);
            var free = true;
            for (var x = box.Left; x < box.Right && free; x++)
            for (var y = box.Bottom; y < box.Top && free; y++)
                free = !_plan.Crypts.ContainsKey(new Vector2i(x, y));

            if (!free)
                continue;

            Room(WGCathedralSiteKind.OneRoom, heart, map, quarter);
            return;
        }
    }

    /// <summary>A building's stair, and the room under it with its way out toward a point. Null if it has no stair.</summary>
    private Mouth? Foot(WGCathedralBuildingPrototype building, Vector2i centre, int quarter, Vector2 toward)
    {
        if (building.Stair is not { } step)
            return null;

        var stair = centre + Turn(step, quarter);
        LayStair(stair, Turn(building.StairOut, quarter));
        var turn = Quarter(toward - new Vector2(stair.X, stair.Y));
        var away = Turn(Vector2i.Down, turn);
        if (building.Under is { } id && _maps.Under.TryGetValue(id, out var under))
            return new Mouth(Room(WGCathedralSiteKind.Foot, stair, under, turn), away, stair);

        // Clear floor round the foot.
        for (var x = -2; x <= 2; x++)
        for (var y = -2; y <= 2; y++)
            _plan.Crypts.TryAdd(stair + new Vector2i(x, y), WGCathedralCell.CryptCell);
        return new Mouth(stair + away * 3, away, stair);
    }

    /// <summary>Leaves the box of a room in the crypts to its map. Gives the tile before its way out.</summary>
    private Vector2i Room(WGCathedralSiteKind kind, Vector2i heart, WGCathedralBuildingPrototype map, int quarter)
    {
        var size = Turned(map.Size, quarter);
        var bounds = Around(heart, size.X, size.Y);
        for (var x = bounds.Left; x < bounds.Right; x++)
        for (var y = bounds.Bottom; y < bounds.Top; y++)
            _plan.Crypts[new Vector2i(x, y)] = WGCathedralCell.Built;

        _plan.CryptSites.Add(new WGCathedralSite(kind, 0, bounds, heart, map, quarter));
        return heart + Turn(Vector2i.Down, quarter) * (map.Size.Y / 2 + 1);
    }

    /// <summary>From a vault to the nearest passage, two tiles wide, with one corner.</summary>
    private void DigVault(Mouth vault, List<Vector2> stops)
    {
        var from = new Vector2(vault.Tile.X, vault.Tile.Y);
        var away = new Vector2(vault.Out.X, vault.Out.Y);
        var start = from + away * 2f;
        List<Vector2>? best = null;
        foreach (var stop in stops.OrderBy(p => (p - from).LengthSquared()))
        {
            // On straight out of the door first, unless that would be back past it.
            var ahead = Vector2.Dot(stop - start, away) > 0f;
            var corner = ahead == (away.X != 0f) ? new Vector2(stop.X, start.Y) : new Vector2(start.X, stop.Y);
            var way = new List<Vector2> { from, start, corner, stop };
            best ??= way;
            if (Barred(start, corner) || Barred(corner, stop))
                continue;

            best = way;
            break;
        }

        for (var i = 0; best != null && i + 1 < best.Count; i++)
            Dig(best[i], best[i + 1], 0);
    }

    /// <summary>A way with two or three doglegs, never under the marsh or into a room. It comes into the round room straight.</summary>
    private List<Vector2> Passage(Mouth mouth, Vector2 room)
    {
        var way = new List<Vector2>();
        var from = new Vector2(mouth.Tile.X, mouth.Tile.Y);
        var start = from + new Vector2(mouth.Out.X, mouth.Out.Y) * 4f;
        for (var tries = 0; tries < 200; tries++)
        {
            way.Clear();
            way.Add(from);
            way.Add(start);
            // Where that can't be from right ahead, a little to one side.
            var end = room + new Angle(Next(-0.005f, 0.005f) * tries).RotateVec(Vector2.Normalize(start - room)) * 14f;
            var along = end - start;
            var across = Vector2.Normalize(new Vector2(-along.Y, along.X));
            var bends = _random.Next(2, 4);
            var side = _random.Next(2) == 0 ? 1 : -1;
            for (var i = 1; i <= bends; i++)
            {
                var u = (i - 0.5f + Next(-0.2f, 0.2f)) / bends;
                way.Add(start + along * u + across * side * Next(9f, 19f));
                side = -side;
            }

            way.Add(end);
            way.Add(room);
            var barred = false;
            for (var i = 1; i + 1 < way.Count; i++)
                barred |= Barred(way[i], way[i + 1]);

            if (!barred)
                break;
        }

        return way;
    }

    /// <summary>Whether a straight way goes under the marsh or too near a room that is there already.</summary>
    private bool Barred(Vector2 from, Vector2 to)
    {
        if (UnderMarsh(from, to))
            return true;

        var steps = Math.Max(1, (int) (to - from).Length());
        foreach (var site in _plan.CryptSites)
        {
            var box = new Box2(site.Bounds.Left, site.Bounds.Bottom, site.Bounds.Right, site.Bounds.Top).Enlarged(Berth);
            for (var i = 0; i <= steps; i++)
            {
                if (box.Contains(from + (to - from) * i / steps))
                    return true;
            }
        }

        return false;
    }

    private bool UnderMarsh(Vector2 from, Vector2 to)
    {
        foreach (var site in Sites(WGCathedralSiteKind.Marsh))
        {
            for (var i = 0; i <= 40; i++)
            {
                if ((from + (to - from) * i / 40f - new Vector2(site.Heart.X, site.Heart.Y)).Length() < 34f)
                    return true;
            }
        }

        return false;
    }

    /// <summary>The point a share of the way along a passage.</summary>
    private static Vector2 Along(List<Vector2> way, float share)
    {
        var length = 0f;
        for (var i = 0; i + 1 < way.Count; i++)
            length += (way[i + 1] - way[i]).Length();

        var left = length * share;
        for (var i = 0; i + 1 < way.Count; i++)
        {
            var leg = way[i + 1] - way[i];
            if (left <= leg.Length())
                return way[i] + Vector2.Normalize(leg) * left;
            left -= leg.Length();
        }

        return way[^1];
    }

    /// <summary>Digs a passage: three wide, or two by two along its length where it is a vault's.</summary>
    private void Dig(Vector2 from, Vector2 to, int half)
    {
        var steps = Math.Max(1, (int) ((to - from).Length() * 2f));
        for (var i = 0; i <= steps; i++)
        {
            var tile = Tile(from + (to - from) * i / steps);
            for (var x = -half; x <= Math.Max(half, 1); x++)
            for (var y = -half; y <= Math.Max(half, 1); y++)
                _plan.Crypts.TryAdd(tile + new Vector2i(x, y), WGCathedralCell.Passage);
        }
    }

    /// <summary>A side room every forty tiles or so, by turns to the left and right, its door to the passage.</summary>
    private void LayCells(List<Vector2> way)
    {
        var length = 0f;
        for (var i = 0; i + 1 < way.Count; i++)
            length += (way[i + 1] - way[i]).Length();

        var side = _random.Next(2) == 0 ? 1 : -1;
        var hidden = false;
        for (var at = Next(24f, 34f); at < length - 30f; at += Next(35f, 45f))
        {
            var p = Along(way, at / length);
            var ahead = Along(way, Math.Min(1f, (at + 1f) / length));
            var across = Vector2.Normalize(new Vector2(p.Y - ahead.Y, ahead.X - p.X)) * side;
            side = -side;
            // The first of them that there is room for is somebody's.
            var kind = hidden || !_maps.Places.ContainsKey(WGCathedralSiteKind.Hide) ? WGCathedralSiteKind.Cell : WGCathedralSiteKind.Hide;
            if (NextMap(kind) is not { } map)
                return;

            var quarter = Quarter(-across);
            var size = Turned(map.Size, quarter);
            var middle = Vector2i.Zero;
            var free = false;
            // As near as there is rock between them.
            for (var off = 5f; off < 12f && !free; off++)
            {
                middle = Tile(p + across * off);
                var box = Around(middle, size.X, size.Y).Enlarged(1);
                free = true;
                for (var x = box.Left; x < box.Right && free; x++)
                for (var y = box.Bottom; y < box.Top && free; y++)
                    free = !_plan.Crypts.ContainsKey(new Vector2i(x, y));
            }

            if (!free)
            {
                _unused[kind].Add(map);
                continue;
            }

            hidden |= kind == WGCathedralSiteKind.Hide;
            var door = Room(kind, middle, map, quarter);
            Dig(p, new Vector2(door.X, door.Y), 0);
        }
    }

    /// <summary>Two wall tiles in three beside a passage are shelves; round everything else the wall is plain.</summary>
    private void LayCryptWalls()
    {
        foreach (var (tile, cell) in _plan.Crypts.ToArray())
        {
            // A room brings its own.
            if (cell == WGCathedralCell.Built)
                continue;

            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var beside = tile + new Vector2i(x, y);
                var shelf = cell == WGCathedralCell.Passage && x * y == 0 && Hash(beside, 13) % 3 != 0;
                if (!_plan.Crypts.TryGetValue(beside, out var there))
                    _plan.Crypts[beside] = shelf ? WGCathedralCell.Shelf : WGCathedralCell.CryptWall;
                else if (there == WGCathedralCell.CryptWall && shelf)
                    _plan.Crypts[beside] = WGCathedralCell.Shelf;
            }
        }

        foreach (var (tile, cell) in _plan.Crypts.ToArray())
        {
            if (cell is not (WGCathedralCell.CryptWall or WGCathedralCell.Shelf))
                continue;

            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                if (_plan.Crypts.GetValueOrDefault(tile + new Vector2i(x, y)) == WGCathedralCell.Round)
                    _plan.Crypts[tile] = WGCathedralCell.BlackWall;
            }
        }
    }
}
