using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>The Shard's plan: the same land from the same seed, everything reached on foot, and every road's other across the world.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralPlanner))]
public sealed class WGCathedralPlannerTest
{
    private const int Radius = 320;

    private static readonly int[] Seeds = Enumerable.Range(1, 40).ToArray();

    /// <summary>What nobody walks through.</summary>
    private static readonly HashSet<WGCathedralCell> Solid = new()
    {
        WGCathedralCell.Built, WGCathedralCell.Hedge,
        WGCathedralCell.Tree, WGCathedralCell.Sapling, WGCathedralCell.Hole, WGCathedralCell.CryptWall, WGCathedralCell.Shelf,
        WGCathedralCell.BlackWall,
    };

    private static bool InChapel(WGCathedralPlan plan, Vector2i tile)
    {
        return plan.Chapels.Any(chapel => Math.Abs(tile.X - chapel.Centre.X) <= 12 && Math.Abs(tile.Y - chapel.Centre.Y) <= 12);
    }

    private static bool InChurch(WGCathedralPlan plan, Vector2i tile)
    {
        return tile.X >= plan.Church.Left && tile.X < plan.Church.Right && tile.Y >= plan.Church.Bottom && tile.Y < plan.Church.Top;
    }

    /// <summary>Which tiles can be walked to, on a flat board of the whole world: a set of tiles is far too slow for forty of them.</summary>
    private sealed class Walked
    {
        private const int Size = Radius * 2 + 1;
        private readonly byte[] _board = new byte[Size * Size];

        /// <summary>A board with nothing barred within a distance of the middle, or with everything barred.</summary>
        public Walked(int open)
        {
            for (var x = -Radius; x <= Radius; x++)
            for (var y = -Radius; y <= Radius; y++)
            {
                if (x * x + y * y >= open * open)
                    this[new Vector2i(x, y)] = 1;
            }
        }

        private byte this[Vector2i tile]
        {
            get => _board[(tile.Y + Radius) * Size + tile.X + Radius];
            set => _board[(tile.Y + Radius) * Size + tile.X + Radius] = value;
        }

        public void Bar(Vector2i tile, bool bar = true)
        {
            this[tile] = bar ? (byte) 1 : (byte) 0;
        }

        public void Bar(Box2i box)
        {
            for (var x = box.Left; x < box.Right; x++)
            for (var y = box.Bottom; y < box.Top; y++)
                Bar(new Vector2i(x, y));
        }

        public void From(Vector2i start)
        {
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            this[start] = 2;
            while (queue.TryDequeue(out var at))
            {
                foreach (var step in Steps)
                {
                    var next = at + step;
                    if (Math.Abs(next.X) > Radius || Math.Abs(next.Y) > Radius || this[next] != 0)
                        continue;

                    this[next] = 2;
                    queue.Enqueue(next);
                }
            }
        }

        public bool Reached(Vector2i tile) => Math.Abs(tile.X) <= Radius && Math.Abs(tile.Y) <= Radius && this[tile] == 2;
    }

    private static readonly Vector2i[] Steps = { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right };

    [Test]
    public void SameSeedSamePlan()
    {
        var first = WGCathedralPlanner.Plan(7, Radius, WGCathedralTestMaps.Maps);
        var second = WGCathedralPlanner.Plan(7, Radius, WGCathedralTestMaps.Maps);
        Assert.That(second.Cells, Has.Count.EqualTo(first.Cells.Count));
        Assert.That(first.Cells.All(pair => second.Cells.TryGetValue(pair.Key, out var cell) && cell == pair.Value));
        Assert.That(first.Crypts.All(pair => second.Crypts.TryGetValue(pair.Key, out var cell) && cell == pair.Value));
        Assert.That(second.Fittings, Is.EqualTo(first.Fittings));
        Assert.That(WGCathedralPlanner.Plan(8, Radius, WGCathedralTestMaps.Maps).Chapels, Is.Not.EqualTo(first.Chapels));
    }

    /// <summary>Everything is reached on foot from a landing field, and every place there is to be is there.</summary>
    [Test]
    public void EverythingIsReachedOnFoot()
    {
        var missing = new Dictionary<WGCathedralSiteKind, int>();
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            foreach (var (kind, wanted) in new[]
                     {
                         (WGCathedralSiteKind.Village, 3), (WGCathedralSiteKind.Well, 3), (WGCathedralSiteKind.Yard, 6), (WGCathedralSiteKind.Landing, 6),
                         (WGCathedralSiteKind.Marsh, 1), (WGCathedralSiteKind.Mirror, 1), (WGCathedralSiteKind.Candles, 1), (WGCathedralSiteKind.Torn, 1),
                         (WGCathedralSiteKind.Hut, 1),
                     })
            {
                missing[kind] = missing.GetValueOrDefault(kind) + wanted - plan.Sites.Count(site => site.Kind == kind);
            }

            var ground = new Walked(Radius - 3);
            foreach (var (tile, cell) in plan.Cells.Where(pair => Solid.Contains(pair.Value)))
                ground.Bar(tile);
            foreach (var chapel in plan.Chapels)
                ground.Bar(new Box2i(chapel.Centre - 12, chapel.Centre + 13));
            foreach (var well in plan.Fittings.Where(f => f.Kind == WGCathedralFitting.Well))
                ground.Bar(well.Tile);
            ground.Bar(plan.Church);
            ground.From(plan.Sites.First(site => site.Kind == WGCathedralSiteKind.Landing).Heart);

            Assert.Multiple(() =>
            {
                Assert.That(ground.Reached(new Vector2i(0, plan.Church.Bottom - 1)), Is.True, $"Seed {seed}: no way to the great door.");
                foreach (var chapel in plan.Chapels)
                    Assert.That(ground.Reached(chapel.Centre + WGCathedralPlanner.Turn(new Vector2i(0, -13), chapel.Quarter)), Is.True, $"Seed {seed}: no way to the {chapel.Kind}.");
                foreach (var road in plan.Roads)
                    Assert.That(ground.Reached(new Vector2i((int) MathF.Round(road.Line[^3].X), (int) MathF.Round(road.Line[^3].Y))), Is.True, $"Seed {seed}: road {road.Index} is cut off.");
                foreach (var stair in plan.WaysDown.Where(stair => !InChapel(plan, stair.Tile) && !InChurch(plan, stair.Tile)))
                    Assert.That(ground.Reached(stair.Exit), Is.True, $"Seed {seed}: the stair at {stair.Tile} is walled in.");
                foreach (var site in plan.Sites.Where(site => site.Kind is WGCathedralSiteKind.Village or WGCathedralSiteKind.Yard))
                {
                    Assert.That(site.Map!.Homes, Is.Not.Empty, $"Nobody belongs in a {site.Kind}.");
                    Assert.That(site.Map.Homes.All(home => ground.Reached(site.Heart + WGCathedralPlanner.Turn(home, site.Quarter))), Is.True, $"Seed {seed}: no way to a home in the {site.Kind} at {site.Heart}.");
                }

                foreach (var scene in plan.Sites.Where(site => site is { Kind: WGCathedralSiteKind.Scene, Map.Homes.Count: > 0 }))
                    Assert.That(scene.Map!.Homes.All(home => ground.Reached(scene.Heart + WGCathedralPlanner.Turn(home, scene.Quarter))), Is.True, $"Seed {seed}: nobody can come to {scene.Map.ID}.");
            });
        }

        Assert.That(missing.Where(pair => pair.Key != WGCathedralSiteKind.Yard).Sum(pair => pair.Value), Is.Zero,
            string.Join(", ", missing.Select(pair => $"{pair.Key} {pair.Value}")));
        Assert.That(missing[WGCathedralSiteKind.Yard], Is.LessThanOrEqualTo(Seeds.Length * 6 / 25), "Too many fields have no graveyard.");
    }

    /// <summary>Whoever walks from their field to the nearest lamp and on to the church comes by the shoes.</summary>
    [Test]
    public void TheShoesStandWhereTheyComeOntoTheRoad()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var shoes = plan.Fittings.Where(fitting => fitting.Kind == WGCathedralFitting.Shoes).Select(fitting => fitting.Tile).ToArray();
            Assert.That(shoes, Is.Unique, $"Seed {seed}");
            foreach (var field in plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Landing))
            {
                var road = plan.Roads.MinBy(road => road.Lamps.Min(lamp => (lamp - field.Heart).LengthSquared))!;
                var first = Array.IndexOf(road.Lamps, road.Lamps.MinBy(lamp => (lamp - field.Heart).LengthSquared));
                Assert.That(road.Lamps.Take(first + 1).Any(lamp => shoes.Count(tile => (tile - lamp).Length < 21f) >= 15), Is.True, $"Seed {seed}, {field.Heart}");
            }
        }
    }

    /// <summary>A ship that sets down in the middle of a landing field isn't heard on any road.</summary>
    [Test]
    public void FieldsAreOutOfHearing()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            foreach (var field in plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Landing))
            {
                Assert.That(plan.Roads.Min(road => road.Line.Min(point => (point - field.Heart).Length())), Is.GreaterThan(30f), $"Seed {seed}, {field.Heart}");
            }
        }
    }

    /// <summary>The Convoy has a way round the world that crosses everything between two stops and stands on none of it.</summary>
    [Test]
    public void TheConvoyHasItsWay()
    {
        Assert.Multiple(() =>
        {
            foreach (var seed in Seeds)
            {
                var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
                var way = plan.Convoy;
                Assert.That(way, Has.Count.GreaterThan(100), $"Seed {seed}");
                if (way.Count == 0)
                    continue;

                Assert.That(way.All(stop => WGCathedralPlanner.Ground(stop).All(tile => plan.Cells[tile] is WGCathedralCell.Track or WGCathedralCell.Rut)), Is.True, $"Seed {seed}: it stands on something.");
                var yard = plan.Chapels.First(chapel => chapel.Kind == WGCathedralChapelKind.Slipway).Centre;
                Assert.That((way[0].At - yard).Length, Is.LessThan(90f), $"Seed {seed}: it doesn't come by the Slipway.");
                for (var i = 0; i < way.Count; i++)
                {
                    Assert.That((way[(i + 1) % way.Count].At - way[i].At).Length, Is.InRange(4f, 90f), $"Seed {seed}, stop {i}");
                    Assert.That((WGCathedralPlanner.Line(way, i, 5)[^1].At - way[i].At).Length, Is.LessThan(300f), $"Seed {seed}, stop {i}: they are strung out.");
                }
            }
        });
    }

    /// <summary>There are crossroads for the Cartographer to sit at, none of them on the Long Road.</summary>
    [Test]
    public void ThereAreCrossroads()
    {
        Assert.Multiple(() =>
        {
            foreach (var seed in Seeds)
            {
                var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
                var places = WGCartographerSystem.Crossroads(plan);
                Assert.That(places, Has.Count.GreaterThanOrEqualTo(3), $"Seed {seed}");
                Assert.That(places.All(place => plan.Cells[place.At.Floored()] == WGCathedralCell.Verge), Is.True, $"Seed {seed}");
            }
        });
    }

    /// <summary>Every road, lamp and chapel has its other straight across, and the Belfry stands across from the Cells.</summary>
    [Test]
    public void EveryRoadHasItsOther()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            for (var k = 0; k < 3; k++)
            {
                Assert.That(plan.Roads[k + 3].Lamps, Is.EqualTo(plan.Roads[k].Lamps.Select(lamp => -lamp)));
                Assert.That(plan.Chapels[k + 3].Centre, Is.EqualTo(-plan.Chapels[k].Centre));
                // None of them is turned. The first has its door toward its road, and so the other has its back to its own.
                Assert.That(plan.Chapels[k].Quarter, Is.Zero);
                Assert.That(plan.Chapels[k + 3].Quarter, Is.Zero);
                var beside = plan.Roads[k].Line.MinBy(p => (p - (Vector2) plan.Chapels[k].Centre).LengthSquared());
                Assert.That(plan.Chapels[k].Centre.Y, Is.GreaterThanOrEqualTo(beside.Y), $"Seed {seed}: the {plan.Chapels[k].Kind} has its back to its road.");
            }

            // But for the way up to the great door, inside the ring: the church has one.
            foreach (var (tile, cell) in plan.Cells.Where(pair => pair.Value == WGCathedralCell.Road && pair.Key.Length > WGCathedralPlanner.RingRadius - 2))
                Assert.That(plan.Cells.GetValueOrDefault(-tile, cell), Is.EqualTo(cell).Or.EqualTo(WGCathedralCell.Verge), $"Seed {seed}: {tile} has no other.");

            var belfry = Array.FindIndex(plan.Chapels, chapel => chapel.Kind == WGCathedralChapelKind.Belfry);
            Assert.That(plan.Chapels[(belfry + 3) % 6].Kind, Is.EqualTo(WGCathedralChapelKind.Cells));
            Assert.That(plan.Chapels.Select(chapel => chapel.Kind).Distinct().Count(), Is.EqualTo(6));

            // Every village's well has one at the very point across.
            var wells = plan.Fittings.Where(f => f.Kind == WGCathedralFitting.Well).Select(f => f.Tile).ToHashSet();
            Assert.That(wells, Has.Count.EqualTo(6));
            Assert.That(wells.All(well => wells.Contains(-well)), Is.True);
        }
    }

    [Test]
    public void NothingOverlaps()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            // The hut is in the marsh.
            var boxes = plan.Sites.Where(site => site.Kind != WGCathedralSiteKind.Hut).Select(site => site.Bounds).Concat(plan.Chapels.Select(chapel => new Box2i(chapel.Centre - 12, chapel.Centre + 13))).ToList();
            boxes.Add(plan.Church);
            Apart(seed, boxes);
            Apart(seed, plan.CryptSites.Select(site => site.Bounds).ToList());

            foreach (var chapel in plan.Chapels)
            {
                for (var x = -12; x <= 12; x++)
                for (var y = -12; y <= 12; y++)
                    Assert.That(plan.Cells.GetValueOrDefault(chapel.Centre + new Vector2i(x, y), WGCathedralCell.Yard), Is.Not.EqualTo(WGCathedralCell.Road), $"Seed {seed}: a road runs through the {chapel.Kind}.");
            }
        }
    }

    /// <summary>The hut stands in the marsh with water on every side of it, and the song doesn't carry there either.</summary>
    [Test]
    public void TheHutStandsInWater()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var hut = plan.Sites.First(site => site.Kind == WGCathedralSiteKind.Hut).Bounds;
            for (var x = hut.Left - 1; x <= hut.Right; x++)
            for (var y = hut.Bottom - 1; y <= hut.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (!hut.Contains(tile))
                    Assert.That(plan.Cells.GetValueOrDefault(tile), Is.EqualTo(WGCathedralCell.Marsh).Or.EqualTo(WGCathedralCell.Reeds), $"Seed {seed}: there is no water at {tile}.");
                Assert.That(WGCathedralPlaceSystem.Where(plan, new Vector2(x, y)).Place, Is.EqualTo(WGCathedralPlace.Marsh), $"Seed {seed}, {tile}");
            }
        }
    }

    private static void Apart(int seed, List<Box2i> boxes)
    {
        for (var i = 0; i < boxes.Count; i++)
        for (var j = i + 1; j < boxes.Count; j++)
        {
            var apart = boxes[i].Right <= boxes[j].Left || boxes[j].Right <= boxes[i].Left || boxes[i].Top <= boxes[j].Bottom || boxes[j].Top <= boxes[i].Bottom;
            Assert.That(apart, Is.True, $"Seed {seed}: {boxes[i]} lies over {boxes[j]}.");
        }
    }

    /// <summary>Every scene stands once beside a road, off it but in sight of it, and a screen from any other.</summary>
    [Test]
    public void ScenesStandByTheRoads()
    {
        var scenes = WGCathedralTestMaps.Maps.Places[WGCathedralSiteKind.Scene];
        var missing = 0;
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var stood = plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Scene).ToList();
            missing += scenes.Length - stood.Count;
            Assert.That(stood.Select(site => site.Map), Is.Unique, $"Seed {seed}: a scene is there twice.");
            for (var i = 0; i < stood.Count; i++)
            {
                var (heart, bounds) = (stood[i].Heart, stood[i].Bounds);
                var off = plan.Roads.SelectMany(road => road.Line).Min(p => (p - (Vector2) heart).Length());
                Assert.That(off, Is.InRange(6f, 13f), $"Seed {seed}: nobody on the road sees the scene at {heart}.");
                for (var j = i + 1; j < stood.Count; j++)
                    Assert.That((stood[j].Heart - heart).Length, Is.GreaterThanOrEqualTo(40f), $"Seed {seed}: two scenes to a screen.");
                // Its own ground, and the way over it where people come to look.
                var own = stood[i].Map!.Walks.Count > 0 ? new[] { WGCathedralCell.Built, WGCathedralCell.Walk } : new[] { WGCathedralCell.Built };
                for (var x = bounds.Left; x < bounds.Right; x++)
                for (var y = bounds.Bottom; y < bounds.Top; y++)
                    Assert.That(own, Does.Contain(plan.Cells[new Vector2i(x, y)]), $"Seed {seed}: something else lies in the scene at {heart}.");
            }
        }

        Assert.That(missing, Is.LessThanOrEqualTo(Seeds.Length * scenes.Length / 25), "Too many scenes find no room.");
    }

    /// <summary>
    /// The middle of one road is the same three times over, with all that stands by it: as far off as the corner of the widest
    /// screen, on its open side from the edge of the road's own ground.
    /// </summary>
    [Test]
    public void TheLongRoadRepeats()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var (index, third) = plan.LongRoad!.Value;
            Assert.That(plan.Chapels[index].Kind, Is.Not.EqualTo(WGCathedralChapelKind.Cells).And.Not.EqualTo(WGCathedralChapelKind.Belfry));
            var stands = plan.Fittings.ToLookup(fitting => fitting.Tile, fitting => fitting.Kind);
            var hedged = MathF.Sign(WGLongRoad.Side(plan.Roads[index].Walked.First(at => WGLongRoad.IsBy(at, third, WGLongRoad.Sight)), third));
            var wrong = new List<string>();
            // The first two of the three against the last two, so the places where one ends and the next begins are among them.
            foreach (var tile in Beside(third, WGLongRoad.Sight).Where(tile => WGLongRoad.Where(tile, third, WGLongRoad.From).Along is var s && s >= 1f && s <= third.Length * 2f - 1f))
            {
                var copy = tile + third;
                if (WGLongRoad.Side(tile, third) * hedged < 17.2f && (Cell(copy) != Cell(tile) || !stands[copy].SequenceEqual(stands[tile])))
                    wrong.Add($"{copy} is {Cell(copy)} with {string.Join(", ", stands[copy])}, and {tile} is {Cell(tile)} with {string.Join(", ", stands[tile])}");
            }

            Assert.That(wrong, Is.Empty, $"Seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
            foreach (var kind in new[] { WGCathedralFitting.Cart, WGCathedralFitting.Stone })
            {
                var tiles = plan.Fittings.Where(fitting => fitting.Kind == kind).Select(fitting => fitting.Tile).ToArray();
                Assert.That(tiles, Has.Length.EqualTo(3), $"Seed {seed}: {kind}");
                Assert.That(tiles, Is.EqualTo(new[] { tiles[0], tiles[0] + third, tiles[0] + third * 2 }), $"Seed {seed}: {kind}");
                Assert.That(Cell(tiles[0]), Is.EqualTo(WGCathedralCell.Verge), $"Seed {seed}: the {kind} stands in the way.");
            }

            continue;

            WGCathedralCell? Cell(Vector2i tile) => plan.Cells.TryGetValue(tile, out var cell) ? cell : null;
        }
    }

    /// <summary>There is a way round it on foot, behind a hedge without a gap, and it leads from the road back to the road.</summary>
    [Test]
    public void ThereIsAWayRoundTheLongRoad()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var (index, third) = plan.LongRoad!.Value;
            foreach (var road in plan.Roads)
            {
                Assert.That((road.Walked[0], road.Walked[^1]), Is.EqualTo((road.Line[0], road.Line[^1])), $"Seed {seed}, road {road.Index}");
                Assert.That(road.Walked.Zip(road.Walked.Skip(1), (from, to) => (to - from).Length()).Max(), Is.LessThan(1.3f), $"Seed {seed}, road {road.Index}");
                if (road.Index != index)
                    Assert.That(road.Walked, Is.SameAs(road.Line));
            }

            var way = plan.Roads[index].Walked;
            Assert.That(way.Where(at => WGLongRoad.IsBy(at, third, 13f)), Is.Empty, $"Seed {seed}: it goes in.");
            Assert.That(Length(way) - Length(plan.Roads[index].Line), Is.InRange(12f, 22f), $"Seed {seed}");
            var barred = new HashSet<string>();
            for (var i = 1; i < way.Length; i++)
            {
                // Two walk beside each other.
                var on = Vector2.Normalize(way[i] - way[i - 1]);
                for (var side = -0.8f; side <= 0.81f; side += 0.4f)
                {
                    var tile = Tile(way[i] + new Vector2(-on.Y, on.X) * side);
                    if (!plan.Cells.TryGetValue(tile, out var cell))
                        barred.Add($"there is no path at {tile}");
                    else if (Solid.Contains(cell) || plan.Fittings.Any(fitting => fitting.Tile == tile))
                        barred.Add($"{cell} at {tile}: {string.Join(", ", plan.Fittings.Where(fitting => fitting.Tile == tile).Select(fitting => fitting.Kind))}");
                }
            }

            Assert.That(barred, Is.Empty, $"Seed {seed}, a third of {third}");

            // Between the hedge's ends nobody comes through to it from the road.
            var (from, step) = (WGLongRoad.At(third, 1.5f, 0f), new Vector2(third.X, third.Y));
            var walked = new Walked(0);
            foreach (var tile in Beside(third, 13f).Where(tile => WGLongRoad.Where(tile, step, WGLongRoad.From).Along is var s && s > 2f && s < third.Length * 3f - 2f))
                walked.Bar(tile, plan.Cells.TryGetValue(tile, out var cell) && cell == WGCathedralCell.Hedge);
            walked.From(Tile(from));
            var beside = way.First(at => WGLongRoad.Where(at, step, WGLongRoad.From).Along is > 20f and < 22f);
            var off = Vector2.Normalize(beside - step * Vector2.Dot(beside, step) / step.LengthSquared());
            Assert.That(walked.Reached(Tile(from + off * 9f)), Is.True, $"Seed {seed}");
            Assert.That(walked.Reached(Tile(from + off * 12.5f)), Is.False, $"Seed {seed}: there is a gap in the hedge.");
        }

        return;

        static float Length(Vector2[] line) => line.Zip(line.Skip(1), (from, to) => (to - from).Length()).Sum();
    }

    private static Vector2i Tile(Vector2 at) => new((int) MathF.Round(at.X), (int) MathF.Round(at.Y));

    /// <summary>Every tile by the road that repeats, so far to either side of its middle.</summary>
    private static IEnumerable<Vector2i> Beside(Vector2i third, float within)
    {
        const int far = 180;
        for (var x = -far; x <= far; x++)
        for (var y = -far; y <= far; y++)
        {
            if (WGLongRoad.IsBy(new Vector2(x, y), third, within))
                yield return new Vector2i(x, y);
        }
    }

    /// <summary>Every passage leads from its chapel's stair to the round room, and its walls are shelves.</summary>
    [Test]
    public void TheCryptsJoin()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            var crypts = new Walked(0);
            foreach (var (tile, cell) in plan.Crypts.Where(pair => !Solid.Contains(pair.Value)))
                crypts.Bar(tile, false);
            crypts.From(plan.RoundRoom);
            Assert.That(plan.WaysDown, Has.Count.GreaterThanOrEqualTo(7 + 5));
            var feet = plan.CryptSites.Where(site => site.Kind == WGCathedralSiteKind.Foot).Select(site => site.Heart).ToHashSet();
            foreach (var stair in plan.WaysDown)
                Assert.That(crypts.Reached(stair.Tile) || feet.Contains(stair.Tile), Is.True, $"Seed {seed}: the stair at {stair.Tile} leads nowhere.");
            Assert.That(plan.CryptSites.Count(site => site.Kind == WGCathedralSiteKind.Cell), Is.GreaterThan(9), $"Seed {seed}: the passages have hardly a room.");
            foreach (var room in plan.CryptSites)
            {
                var door = room.Heart + WGCathedralPlanner.Turn(Vector2i.Down, room.Quarter) * (room.Map!.Size.Y / 2 + 1);
                // Nobody walks into the one room behind every door.
                Assert.That(crypts.Reached(door), Is.EqualTo(room.Kind != WGCathedralSiteKind.OneRoom), $"Seed {seed}: the {room.Kind} at {room.Heart}.");
            }

            Assert.That(plan.Crypts.Values.Count(cell => cell == WGCathedralCell.Shelf), Is.GreaterThan(1200));
        }
    }

    [Test]
    public void ASmallWorldPlansToo()
    {
        foreach (var seed in Seeds)
        {
            var plan = WGCathedralPlanner.Plan(seed, 128, WGCathedralTestMaps.Maps);
            Assert.That(plan.Roads, Has.Length.EqualTo(2));
            Assert.That(plan.Chapels.Select(chapel => chapel.Kind), Is.EquivalentTo(new[] { WGCathedralChapelKind.Belfry, WGCathedralChapelKind.Cells }));
            Assert.That(plan.Chapels.All(chapel => chapel.Centre.Length + 18 < 128), Is.True);
            Assert.That(plan.Cells.Keys.All(tile => tile.Length < 128), Is.True);
        }
    }

    /// <summary>Draws a plan as a picture, ground and crypts. For whoever changes the planner.</summary>
    [Test, Explicit]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    [TestCase(5)]
    public void Draw(int seed)
    {
        var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
        Write(plan, plan.Cells, plan.Fittings, $"shard-{seed}.ppm");
        Write(plan, plan.Crypts, new List<WGCathedralFittingSite>(), $"shard-{seed}-crypts.ppm");
        TestContext.Out.WriteLine($"{plan.Cells.Count} ground cells, {plan.Crypts.Count} crypt cells, {plan.Fittings.Count} fittings.");
        foreach (var group in plan.Cells.Values.Concat(plan.Crypts.Values).GroupBy(cell => cell))
            TestContext.Out.WriteLine($"{group.Key}: {group.Count()}");
    }

    private static void Write(WGCathedralPlan plan, Dictionary<Vector2i, WGCathedralCell> cells, List<WGCathedralFittingSite> fittings, string name)
    {
        const int size = Radius * 2 + 1;
        var pixels = new byte[size * size * 3];
        void Put(Vector2i tile, uint colour)
        {
            var i = ((Radius - tile.Y) * size + tile.X + Radius) * 3;
            if (i < 0 || i + 2 >= pixels.Length)
                return;
            pixels[i] = (byte) (colour >> 16);
            pixels[i + 1] = (byte) (colour >> 8);
            pixels[i + 2] = (byte) colour;
        }

        for (var x = -Radius; x <= Radius; x++)
        for (var y = -Radius; y <= Radius; y++)
            Put(new Vector2i(x, y), x * x + y * y < Radius * Radius ? 0x3A3542u : 0x0E0B10u);
        foreach (var (tile, cell) in cells)
            Put(tile, Colours.GetValueOrDefault(cell, 0xFF00FFu));
        foreach (var fitting in fittings)
            Put(fitting.Tile, fitting.Kind == WGCathedralFitting.Lamp ? 0xFFD090u : fitting.Kind == WGCathedralFitting.Well ? 0x60C0FFu : 0xFF6040u);
        foreach (var chapel in plan.Chapels)
        {
            for (var i = -12; i <= 12; i++)
            {
                foreach (var side in new[] { -12, 12 })
                {
                    Put(chapel.Centre + new Vector2i(i, side), 0xC43C2Cu);
                    Put(chapel.Centre + new Vector2i(side, i), 0xC43C2Cu);
                }

                Put(chapel.Centre + WGCathedralPlanner.Turn(new Vector2i(Math.Clamp(i, -1, 1), -12), chapel.Quarter), 0xFFFFFFu);
            }
        }

        foreach (var stair in plan.WaysDown)
            Put(stair.Tile, 0x40FF40u);

        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, name);
        using var stream = File.Create(path);
        stream.Write(Encoding.ASCII.GetBytes($"P6 {size} {size} 255\n"));
        stream.Write(pixels);
        TestContext.Out.WriteLine(path);
    }

    private static readonly Dictionary<WGCathedralCell, uint> Colours = new()
    {
        [WGCathedralCell.Road] = 0x96909C, [WGCathedralCell.Verge] = 0x6B6272, [WGCathedralCell.Path] = 0x7C7480, [WGCathedralCell.Bridge] = 0xA08060,
        [WGCathedralCell.Grave] = 0xC8C8D0, [WGCathedralCell.OpenGrave] = 0xFFE0B8, [WGCathedralCell.Yard] = 0x4C4650, [WGCathedralCell.YardGrave] = 0xA0A0B0,
        [WGCathedralCell.Built] = 0x604020, [WGCathedralCell.Walk] = 0xB08050, [WGCathedralCell.Hedge] = 0x304830, [WGCathedralCell.Tree] = 0x100C14,
        [WGCathedralCell.Sapling] = 0x1C1822, [WGCathedralCell.Marsh] = 0x182C28, [WGCathedralCell.Reeds] = 0x506848, [WGCathedralCell.Close] = 0x5C5664,
        [WGCathedralCell.Mirror] = 0x9098C0, [WGCathedralCell.Candles] = 0xA09050, [WGCathedralCell.Hole] = 0x000000, [WGCathedralCell.Passage] = 0x807888,
        [WGCathedralCell.CryptCell] = 0xA09070, [WGCathedralCell.Round] = 0xC04040, [WGCathedralCell.CryptWall] = 0x282430, [WGCathedralCell.Shelf] = 0x4060A0,
        [WGCathedralCell.BlackWall] = 0x080608, [WGCathedralCell.Track] = 0x4A3C34, [WGCathedralCell.Rut] = 0x8A6A50,
    };
}
