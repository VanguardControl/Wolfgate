using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Land;

namespace Content.Server._WG.Cathedral.Land;

public sealed partial class WGCathedralPlanner
{
    /// <summary>Tiles between two of the Convoy's stops, and how far it can go in one where something is in the way, in stops.</summary>
    private const int StopApart = 6, StopsOver = 12;

    /// <summary>How far to either side of the Slipway it may start, in stops.</summary>
    private const int Beside = 12;

    /// <summary>Half the length and half the width of the ground a hull of the Convoy has at each stop.</summary>
    public const int ConvoyHalfLong = 12, ConvoyHalfWide = 7;

    /// <summary>Half the space between the two furrows.</summary>
    private const float Furrows = 3f;

    /// <summary>Finds the Convoy's loop outside the chapels, from the Slipway and back, and keeps its ground clear of trees.</summary>
    private void LayConvoy()
    {
        if (!_full || Array.Find(_plan.Chapels, chapel => chapel.Kind == WGCathedralChapelKind.Slipway) is not { Kind: WGCathedralChapelKind.Slipway } yard)
            return;

        float inner = _radius * 0.7f, outer = _radius * 0.9f;
        const int step = 2;
        var turns = (int) (MathF.Tau * (inner + outer) / 2f / StopApart);
        var rings = Math.Min((int) ((outer - inner) / step) + 1, 64);
        var first = Atan2(yard.Centre.Y, yard.Centre.X);

        // How many tiles are laid below and to the left of each, so that a box of them is four sums.
        var size = _radius * 2 + 2;
        var sums = new int[size, size];
        for (var x = 1; x < size; x++)
        for (var y = 1; y < size; y++)
        {
            sums[x, y] = sums[x - 1, y] + sums[x, y - 1] - sums[x - 1, y - 1] + (Laid(new Vector2i(x - 1 - _radius, y - 1 - _radius)) ? 1 : 0);
        }

        // A ship left on a landing field would stop it, so it keeps off them if there is any way round that does.
        var free = new bool[turns, rings];
        foreach (var (a, r) in Find(true) ?? Find(false) ?? new List<(int, int)>())
        {
            _plan.Convoy.Add(new WGConvoyStop(Tile(At(a, r)), Quarter(Away(a))));
        }

        for (var i = 0; i < _plan.Convoy.Count; i++)
        {
            var stop = _plan.Convoy[i];
            foreach (var tile in Ground(stop))
            {
                Lay(tile, WGCathedralCell.Track);
            }

            // What it has worn into the ground, wherever it doesn't cross anything.
            var next = _plan.Convoy[(i + 1) % _plan.Convoy.Count].At;
            var way = new Vector2(next.X - stop.At.X, next.Y - stop.At.Y);
            for (var along = 0f; along < way.Length(); along += 0.5f)
            {
                var on = new Vector2(stop.At.X, stop.At.Y) + Vector2.Normalize(way) * along;
                var side = Vector2.Normalize(new Vector2(-way.Y, way.X)) * Furrows;
                foreach (var tile in new[] { Tile(on + side), Tile(on - side) })
                {
                    if (_plan.Cells.GetValueOrDefault(tile, WGCathedralCell.Track) == WGCathedralCell.Track)
                        Lay(tile, WGCathedralCell.Rut, true);
                }
            }
        }

        return;

        Vector2 At(int a, int r) => Out(a) * (inner + r * step);
        Vector2 Out(int a) => Way(first + MathF.Tau * a / turns);
        Vector2 Away(int a) => new(-Out(a).Y, Out(a).X);

        int Sum(int x, int y) => sums[Math.Clamp(x + _radius, 0, size - 1), Math.Clamp(y + _radius, 0, size - 1)];

        // From whichever place by the yard is nearest it and can be come back to.
        List<(int, int)>? Find(bool offFields)
        {
            for (var a = 0; a < turns; a++)
            for (var r = 0; r < rings; r++)
            {
                free[a, r] = Free(At(a, r), Away(a), offFields);
            }

            var loops = new Dictionary<int, ulong>();
            foreach (var (start, from) in Enumerable.Range(-Beside, Beside * 2 + 1).SelectMany(a => Enumerable.Range(0, rings).Select(r => (Start: (a + turns) % turns, From: r)))
                         .Where(place => free[place.Start, place.From]).OrderBy(place => (At(place.Start, place.From) - yard.Centre).LengthSquared()))
            {
                if (!loops.TryGetValue(start, out var rounds))
                    loops[start] = rounds = Loops(start);
                if ((rounds >> from & 1) != 0)
                    return Round(start, from);
            }

            return null;
        }

        bool Free(Vector2 at, Vector2 way, bool offFields)
        {
            var room = Room(new WGConvoyStop(Tile(at), Quarter(way)));
            if (Sum(room.Right, room.Top) - Sum(room.Left, room.Top) - Sum(room.Right, room.Bottom) + Sum(room.Left, room.Bottom) > 0)
                return false;

            if (offFields && _plan.Sites.Any(site => site.Kind == WGCathedralSiteKind.Landing && site.Bounds.Intersects(room)))
                return false;

            return !ByLongRoad(room.Center, (Vector2) room.Size / 2f);
        }

        // The rings on which there is a way round from a place and back to it, as bits. One pass finds them all.
        ulong Loops(int start)
        {
            var reach = new ulong[turns + 1, rings];
            for (var r = 0; r < rings; r++)
            {
                reach[0, r] = free[start, r] ? 1UL << r : 0;
            }

            for (var a = 1; a <= turns; a++)
            for (var r = 0; r < rings; r++)
            {
                if (!free[(start + a) % turns, r])
                    continue;

                for (var back = 1; back <= Math.Min(StopsOver, a); back++)
                for (var was = Math.Max(0, r - back); was <= Math.Min(rings - 1, r + back); was++)
                {
                    reach[a, r] |= reach[a - back, was];
                }
            }

            var loops = 0UL;
            for (var r = 0; r < rings; r++)
            {
                loops |= reach[turns, r] & 1UL << r;
            }

            return loops;
        }

        // The shortest way round that starts and ends on one ring.
        List<(int, int)>? Round(int start, int from)
        {
            var cost = new float[turns + 1, rings];
            var came = new (int A, int R)[turns + 1, rings];
            for (var a = 0; a <= turns; a++)
            for (var r = 0; r < rings; r++)
            {
                cost[a, r] = float.PositiveInfinity;
            }

            cost[0, from] = 0f;
            for (var a = 1; a <= turns; a++)
            for (var r = 0; r < rings; r++)
            {
                if (!free[(start + a) % turns, r])
                    continue;

                for (var back = 1; back <= Math.Min(StopsOver, a); back++)
                for (var was = Math.Max(0, r - back); was <= Math.Min(rings - 1, r + back); was++)
                {
                    if (float.IsPositiveInfinity(cost[a - back, was]))
                        continue;

                    var here = cost[a - back, was] + (At(start + a, r) - At(start + a - back, was)).Length() + (back - 1) * (back - 1) * 3f + Math.Abs(r - was) * 1.5f;
                    if (here < cost[a, r])
                        (cost[a, r], came[a, r]) = (here, (a - back, was));
                }
            }

            if (float.IsPositiveInfinity(cost[turns, from]))
                return null;

            var way = new List<(int, int)>();
            for (var at = came[turns, from]; at.A > 0; at = came[at.A, at.R])
            {
                way.Add(((start + at.A) % turns, at.R));
            }

            way.Add((start, from));
            way.Reverse();
            return way;
        }
    }

    /// <summary>Where each hull stands while the first is at a stop: the nearest stop behind that is clear of those ahead.</summary>
    public static WGConvoyStop[] Line(IReadOnlyList<WGConvoyStop> way, int head, int hulls)
    {
        var line = new WGConvoyStop[hulls];
        var at = head;
        for (var i = 0; i < hulls; i++)
        {
            for (var back = 0; back < way.Count; back++, at--)
            {
                line[i] = way[(at % way.Count + way.Count) % way.Count];
                if (line.Take(i).All(other => !Room(other).Intersects(Room(line[i]))))
                    break;
            }
        }

        return line;
    }

    /// <summary>The ground that a hull of the Convoy has at a stop, as a box: its right and top edges are not in it.</summary>
    public static Box2i Room(WGConvoyStop stop)
    {
        var half = stop.Quarter % 2 == 0 ? new Vector2i(ConvoyHalfWide, ConvoyHalfLong) : new Vector2i(ConvoyHalfLong, ConvoyHalfWide);
        return new Box2i(stop.At - half, stop.At + half + Vector2i.One);
    }

    /// <summary>The ground that a hull of the Convoy has at a stop.</summary>
    public static IEnumerable<Vector2i> Ground(WGConvoyStop stop)
    {
        var room = Room(stop);
        for (var x = room.Left; x < room.Right; x++)
        for (var y = room.Bottom; y < room.Top; y++)
        {
            yield return new Vector2i(x, y);
        }
    }
}
