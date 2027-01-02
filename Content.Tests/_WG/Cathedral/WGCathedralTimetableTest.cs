using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Strange;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Cathedral;

/// <summary>Everyone on the Shard's roads walks one turn and is back where they began, on ground that can be walked on.</summary>
[TestFixture]
[TestOf(typeof(WGTimetableBuilder))]
public sealed class WGCathedralTimetableTest
{
    private const int Radius = 320;

    private static readonly (int Seed, WGCathedralPlan Plan, WGCathedralTimetable Table)[] Worlds = Enumerable.Range(1, 8)
        .AsParallel().AsOrdered().WithDegreeOfParallelism(4)
        .Select(seed =>
        {
            var plan = WGCathedralPlanner.Plan(seed, Radius, WGCathedralTestMaps.Maps);
            return (seed, plan, WGTimetableBuilder.Build(plan, seed));
        }).ToArray();

    private static readonly HashSet<WGCathedralCell> Barred = new()
    {
        WGCathedralCell.Grave, WGCathedralCell.OpenGrave, WGCathedralCell.YardGrave, WGCathedralCell.Built, WGCathedralCell.Hedge, WGCathedralCell.Tree, WGCathedralCell.Sapling, WGCathedralCell.Marsh,
        WGCathedralCell.Reeds, WGCathedralCell.Hole,
    };

    private static bool InChurch(WGCathedralPlan plan, Vector2i tile)
    {
        return tile.X >= plan.Church.Left && tile.X < plan.Church.Right && tile.Y >= plan.Church.Bottom && tile.Y < plan.Church.Top;
    }

    private static Vector2i Tile(Vector2 p) => new((int) MathF.Round(p.X), (int) MathF.Round(p.Y));

    [Test]
    public void EveryoneIsThere()
    {
        foreach (var (seed, _, table) in Worlds)
        {
            Assert.Multiple(() =>
            {
                Assert.That(table.Stays, Is.EqualTo(148 + WGCathedralTimetable.Squads * WGCathedralTimetable.SquadSize + WGCathedralTimetable.Packs * WGCathedralTimetable.PackSize), $"seed {seed}");
                Assert.That(table.Lines, Has.Length.EqualTo(table.Stays + table.Kept.Length), $"seed {seed}");
                Assert.That(table.Lines.Count(line => line.File >= 0), Is.EqualTo(48), $"seed {seed}");
                Assert.That(table.Beadles, Is.EqualTo(148), $"seed {seed}");
                Assert.That(table.Lines.Select(line => line.Seed), Is.EqualTo(Enumerable.Range(0, table.Lines.Length)), $"seed {seed}");
                Assert.That(table.Kept, Has.Length.EqualTo(24), $"seed {seed}");
                Assert.That(table.Kept.All(line => line.Kept), $"seed {seed}");
            });
        }
    }

    /// <summary>No line walks through anything, leaves the plan's ground or jumps, but over the edge, and all of them end where they began.</summary>
    [Test]
    public void TheyKeepToTheGround()
    {
        foreach (var (seed, plan, table) in Worlds)
        {
            var posts = plan.Fittings.Where(fitting => fitting.Kind is WGCathedralFitting.Lamp or WGCathedralFitting.Well)
                .Select(fitting => fitting.Tile).ToHashSet();
            var wrong = new List<string>();
            foreach (var line in table.Lines.Concat(table.Kept))
            {
                var last = line.WhereWalked(WGTimetableLine.Moving - 0.25);
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 0.25)
                {
                    var place = line.WhereWalked(t);
                    var tile = Tile(place.At);
                    var step = (place.At - last.At).Length();
                    var over = last.At.Length() > Radius - 10 && place.At.Length() > Radius - 10 && step > 600;
                    if (step > 1.5f && !over)
                        wrong.Add($"line {line.Seed} file {line.File} jumps {step:0.0} at {t}: {last.At} to {place.At}");
                    if (!InChurch(plan, tile) && (!plan.Cells.TryGetValue(tile, out var cell) || Barred.Contains(cell) || posts.Contains(tile)))
                        wrong.Add($"line {line.Seed} file {line.File} stands on {(plan.Cells.TryGetValue(tile, out var on) ? on : "nothing")} at {tile}, {t} s");
                    last = place;
                }
            }

            Assert.That(wrong, Is.Empty, $"seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
        }
    }

    /// <summary>Nobody's line goes onto the road that repeats. They walk round it behind its hedge, the files too.</summary>
    [Test]
    public void TheyGoRoundTheLongRoad()
    {
        const float hedge = 11f, path = 17f;
        foreach (var (seed, plan, table) in Worlds)
        {
            var third = plan.LongRoad!.Value.Third;
            var wrong = new List<string>();
            var round = new HashSet<int>();
            foreach (var line in table.Lines.Concat(table.Gaps).Concat(table.Kept))
            {
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 0.5)
                {
                    var at = line.WhereWalked(t).At;
                    if (WGLongRoad.IsBy(at, third, hedge))
                        wrong.Add($"line {line.Seed} file {line.File} is on it at {t} s: {at}");
                    else if (WGLongRoad.IsBy(at, third, path))
                        round.Add(line.File);
                }
            }

            Assert.That(wrong, Is.Empty, $"seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
            Assert.That(round, Has.Count.EqualTo(2).And.Contains(-1), $"seed {seed}: of the files, only the one that has that road goes round it.");
        }
    }

    /// <summary>Nobody moves on the stroke, and one turn later everyone is where they were.</summary>
    [Test]
    public void TheyStopOnTheStrokeAndComeRound()
    {
        var (_, _, table) = Worlds[0];
        var turn = TimeSpan.FromSeconds(WGTimetableLine.Turn);
        foreach (var line in table.Lines)
        {
            for (var breath = 0; breath < 6; breath++)
            {
                var stroke = TimeSpan.FromSeconds(breath * WGCathedralBreath.Length + WGCathedralBreath.Stroke);
                Assert.That(line.Where(stroke + TimeSpan.FromSeconds(3.9)).At, Is.EqualTo(line.Where(stroke).At));
                var now = stroke - TimeSpan.FromSeconds(31.3);
                Assert.That((line.Where(now + turn).At - line.Where(now).At).Length(), Is.LessThan(0.01f));
            }
        }
    }

    /// <summary>A file steps in off the edge by the road the hand has just lain on, and is never turned round.</summary>
    [Test]
    public void FilesKeepTheHandsTime()
    {
        foreach (var (seed, plan, table) in Worlds)
        {
            for (var file = 0; file < 3; file++)
            {
                var lead = table.Lines.First(line => line.File == file);
                var stroke = TimeSpan.FromSeconds(file * 2 * WGCathedralBreath.Length + WGCathedralBreath.Stroke);
                Assert.That(WGCathedralBreath.Over(stroke, 6), Is.EqualTo(file * 2));
                var enters = lead.Where(TimeSpan.FromSeconds((file * 2 + 1) * WGCathedralBreath.Length + 1));
                var road = plan.Roads[file * 2];
                Assert.That((enters.At - Vector2.Normalize(road.Line[^1]) * (Radius - 11)).Length(), Is.LessThan(3f), $"seed {seed} file {file}");
                Assert.That(lead.Stops, Has.Count.EqualTo(2));
                Assert.That(lead.Stops[1].Seconds, Is.GreaterThan(15f), $"seed {seed} file {file} has no time in the nave");
            }
        }
    }

    /// <summary>There is room for two more behind the fourth pair of a file and behind the last, and nobody ever comes near it.</summary>
    [Test]
    public void FilesLeaveAGap()
    {
        foreach (var (seed, _, table) in Worlds)
        {
            const int people = WGTimetableBuilder.FilePairs * 2;
            Assert.That(table.Files + table.Gaps.Length / 2 * people, Is.EqualTo(table.Beadles), $"seed {seed}");
            for (var gap = 0; gap < table.Gaps.Length; gap++)
            {
                var file = table.Lines.Skip(table.Files + gap / 2 * people).Take(people).ToArray();
                Assert.That(file.Select(line => line.File), Has.All.EqualTo(table.Gaps[gap].File), $"seed {seed}");
                // From the head of the file on, the two who go before it and the two who come after.
                var before = file[(gap % 2 + 1) * WGTimetableBuilder.FileGap * 2 - 1];
                Assert.That(table.Gaps[gap].Behind - before.Behind, Is.EqualTo(WGTimetableBuilder.FileSpacing).Within(0.01f), $"seed {seed} gap {gap}");
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 2)
                {
                    var place = table.Gaps[gap].WhereWalked(t);
                    // In the church they fold up, two rows deep.
                    if (place.At.Length() < WGCathedralPlanner.RingRadius - 5f || place.At.Length() > Radius - 30)
                        continue;

                    Assert.That(file.Min(line => (line.WhereWalked(t).At - place.At).Length()), Is.GreaterThan(0.8f), $"seed {seed} gap {gap} at {t}");
                }
            }
        }
    }

    /// <summary>Who stays walks the line that was kept for them, in no squad. Those who pass such a line say good evening to it, and to nobody else just then.</summary>
    [Test]
    public void KeptLinesAreGreeted()
    {
        foreach (var (seed, _, table) in Worlds)
        {
            for (var kept = 0; kept < table.Kept.Length; kept++)
            {
                var line = table.Lines[table.Stays + kept];
                Assert.That(table.SquadOf(table.Stays + kept), Is.EqualTo(-1));
                Assert.That(line.WhereWalked(77), Is.EqualTo(table.Kept[kept].WhereWalked(77)), $"seed {seed}");
                Assert.That(line.Kept, Is.False, $"seed {seed}");
            }

            foreach (var greet in table.Greets)
            {
                var (caller, place) = (table.Lines[greet.Caller].WhereWalked(greet.At), table.Kept[greet.Answerer].WhereWalked(greet.At));
                Assert.That((caller.At - place.At).Length(), Is.LessThan(4f), $"seed {seed}: line {greet.Caller} calls across the world at {greet.At}");
                Assert.That((caller.Doing, place.Doing), Is.EqualTo((WGDoing.Walk, WGDoing.Walk)));
                Assert.That(table.Meets.Where(meet => meet.Caller == greet.Caller || meet.Answerer == greet.Caller).Select(meet => Math.Abs(meet.At - greet.At)), Has.All.GreaterThan(7.9),
                    $"seed {seed}: line {greet.Caller} talks to two at once");
            }

            var greeted = table.Greets.Select(greet => greet.Answerer).Distinct().Count();
            TestContext.Out.WriteLine($"seed {seed}: {table.Greets.Length} good evenings a turn, on {greeted} of {table.Kept.Length} lines");
            Assert.That(greeted, Is.GreaterThan(table.Kept.Length / 2), $"seed {seed}");
        }
    }

    /// <summary>Beadles walk close together, and a chapel's squad is home when the hand is on it and gone after it when it has left.</summary>
    [Test]
    public void BeadlesWalkInSquads()
    {
        foreach (var (seed, plan, table) in Worlds)
        {
            for (var squad = 0; squad < WGCathedralTimetable.Squads; squad++)
            {
                var first = table.LineOf(squad);
                Assert.That(table.SquadOf(first), Is.EqualTo(squad));
                var men = table.Lines.Skip(first).Take(WGCathedralTimetable.SquadSize).ToArray();
                Assert.That(men[0].Stops.Select(stop => stop.Seconds), Has.All.GreaterThan(5f), $"seed {seed} squad {squad} has no rest");
                Assert.That(men[0].Length / WGTimetableLine.Pace + men[0].Stops.Sum(stop => stop.Seconds), Is.EqualTo((float) WGTimetableLine.Moving).Within(0.5f));
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 3)
                {
                    var lead = men[0].WhereWalked(t).At;
                    Assert.That(men.Max(man => (man.WhereWalked(t).At - lead).Length()), Is.LessThan(5f), $"seed {seed} squad {squad} at {t}");
                }
            }

            for (var chapel = 0; chapel < 6; chapel++)
            {
                var lead = table.Lines[table.LineOf(chapel + 1)];
                var centre = new Vector2(plan.Chapels[chapel].Centre.X, plan.Chapels[chapel].Centre.Y);
                var stroke = TimeSpan.FromSeconds(chapel * WGCathedralBreath.Length + WGCathedralBreath.Stroke);
                Assert.That((lead.Where(stroke).At - centre).Length(), Is.LessThan(20f), $"seed {seed} chapel {chapel}");
                Assert.That((lead.Where(stroke + TimeSpan.FromSeconds(60)).At - centre).Length(), Is.GreaterThan(40f), $"seed {seed} chapel {chapel}");
                var back = Enumerable.Range(1, 6).First(n => (lead.Where(stroke + TimeSpan.FromSeconds(n * WGCathedralBreath.Length)).At - centre).Length() < 20f);
                Assert.That(back, Is.InRange(2, 3), $"seed {seed} chapel {chapel}");
            }
        }
    }

    /// <summary>Hounds run four together, on their own lines behind all the beadles', and the two packs are never on top of each other.</summary>
    [Test]
    public void HoundsRunInPacks()
    {
        foreach (var (seed, _, table) in Worlds)
        {
            var packs = Enumerable.Range(WGCathedralTimetable.Squads, WGCathedralTimetable.Packs).ToArray();
            foreach (var pack in packs)
            {
                var first = table.LineOf(pack);
                var hounds = Enumerable.Range(first, WGCathedralTimetable.PackSize).ToArray();
                Assert.That(hounds.Select(table.SquadOf), Has.All.EqualTo(pack));
                Assert.That(WGCathedralTimetable.IsPack(pack), Is.True);
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 3)
                {
                    var lead = table.Lines[first].WhereWalked(t).At;
                    Assert.That(hounds.Max(hound => (table.Lines[hound].WhereWalked(t).At - lead).Length()), Is.LessThan(4f), $"seed {seed} pack {pack} at {t}");
                }
            }

            Assert.That(table.LineOf(packs[^1]) + WGCathedralTimetable.PackSize, Is.EqualTo(table.Stays));
            var apart = Enumerable.Range(0, (int) WGTimetableLine.Moving)
                .Count(t => (table.Lines[table.LineOf(packs[0])].WhereWalked(t).At - table.Lines[table.LineOf(packs[1])].WhereWalked(t).At).Length() > 30f);
            Assert.That(apart, Is.GreaterThan(WGTimetableLine.Moving * 0.7), $"seed {seed}");
        }
    }

    /// <summary>Stand anywhere by a road and people pass; it is never empty for long.</summary>
    [Test]
    public void TheRoadsAreWalked()
    {
        const int step = 2;
        foreach (var (seed, plan, table) in Worlds)
        {
            var steps = (int) WGTimetableLine.Moving / step;
            // Not the beadles, who are few in a small round.
            var places = table.Lines.Take(table.Beadles).Select(line => Enumerable.Range(0, steps).Select(t => line.WhereWalked(t * step).At).ToArray()).ToArray();
            var empty = 0;
            var spots = 0;
            var longest = 0;
            var gaps = new List<int>();
            foreach (var road in plan.Roads)
            {
                for (var i = 5; i < road.Walked.Length; i += 20)
                {
                    spots++;
                    var run = 0;
                    for (var t = 0; t < steps; t++)
                    {
                        if (places.Any(line => Math.Abs(line[t].X - road.Walked[i].X) < 10f && Math.Abs(line[t].Y - road.Walked[i].Y) < 7f))
                        {
                            if (run > 0)
                                gaps.Add(run);
                            run = 0;
                            continue;
                        }

                        empty++;
                        run += step;
                        longest = Math.Max(longest, run);
                    }
                }
            }

            gaps.Sort();
            var share = empty / (float) (spots * steps);
            TestContext.Out.WriteLine($"seed {seed}: nobody in sight {share:P0}, usually for {gaps[gaps.Count / 2]} s, a tenth over {gaps[gaps.Count * 9 / 10]} s, at most {longest} s; {table.Meets.Length} meetings a turn");
            Assert.That(share, Is.LessThan(0.45f), $"seed {seed}");
        }
    }

    /// <summary>Somebody comes to sit before the viewport, and somebody goes through the door that stands by itself.</summary>
    [Test]
    public void PeopleComeToTheScenes()
    {
        var (visited, left) = (0, new List<string>());
        foreach (var (seed, plan, table) in Worlds)
        {
            foreach (var scene in plan.Sites.Where(site => site is { Kind: WGCathedralSiteKind.Scene, Map.Homes.Count: > 0 }))
            {
                var tile = scene.Heart + WGCathedralPlanner.Turn(scene.Map!.Homes[0], scene.Quarter);
                var spot = new Vector2(tile.X, tile.Y);
                if (table.Lines.Take(table.Beadles).Any(line => line.Way.Any(point => (point.At - spot).LengthSquared() < 0.01f)))
                    visited++;
                else
                    left.Add($"seed {seed}: {scene.Heart}, {scene.Map.Size}");
            }
        }

        Assert.That(visited, Is.GreaterThan(Worlds.Length));
        Assert.That(left, Has.Count.LessThanOrEqualTo(2), string.Join("; ", left));
    }

    /// <summary>The ships' wide berth, how far off one a line can leave its way for her, and how much faster anybody goes meanwhile.</summary>
    private const float Berth = 2.3f, Leaves = 125f, Faster = 1.3f;

    /// <summary>With ships down on the roads everybody goes round them, over ground that can be walked on and no faster than they can, and a way off they are where they always were.</summary>
    [Test]
    public void TheyGoRoundShips()
    {
        foreach (var (seed, plan, table) in Worlds)
        {
            var random = new Random(seed);
            var ships = new List<(Vector2 At, WGGroundedShip Ship)>();
            foreach (var road in plan.Roads)
            {
                for (var i = road.Line.Length / 3; i < road.Line.Length * 4 / 5 && ships.Count <= road.Index / 2; i++)
                {
                    var at = road.Line[i] + new Vector2(random.NextSingle() * 12f - 6f, random.NextSingle() * 12f - 6f);
                    if (Lands(plan, at, new Vector2(8f + random.NextSingle() * 12f, 14f + random.NextSingle() * 22f), random.NextSingle() * MathF.Tau) is { } ship)
                        ships.Add((at, ship));
                }
            }

            Assert.That(ships, Has.Count.EqualTo(3), $"seed {seed}");
            var bent = WGTimetableBuilder.Round(plan, table, ships.Select(one => one.Ship).ToArray(), Stands);
            var wrong = new List<string>();
            var round = 0;
            foreach (var (was, line) in table.Lines.Concat(table.Gaps).Concat(table.Kept).Zip(bent.Lines.Concat(bent.Gaps).Concat(bent.Kept)))
            {
                wrong.AddRange(Faults(plan, was, line, ships));
                var met = Enumerable.Range(0, (int) WGTimetableLine.Moving * 4).Any(n => ships.Any(one => one.Ship.Holds(was.WhereWalked(n / 4f).At, Berth + 1f)));
                if (!ReferenceEquals(was, line))
                    round++;
                else if (met && ships.Any(one => Enumerable.Range(0, (int) WGTimetableLine.Moving).Any(t => one.Ship.Holds(was.WhereWalked(t).At))))
                    wrong.Add($"line {line.Seed} is left as it was");
                if (!met && !ReferenceEquals(was, line))
                    wrong.Add($"line {line.Seed} is bent for no ship");
            }

            wrong.AddRange(OnOneSpot(table, bent));
            Assert.That(wrong, Is.Empty, $"seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
            Assert.That(round, Is.GreaterThan(20), $"seed {seed}");
            Assert.That(bent.Lines, Has.Length.EqualTo(table.Lines.Length), $"seed {seed}");
        }
    }

    /// <summary>Whoever only goes to where a ship lies now, and back, waits before her for as long, each on a spot of their own.</summary>
    [Test]
    public void TheyWaitBeforeAShip()
    {
        var waits = 0;
        foreach (var (seed, plan, table) in Worlds)
        {
            var random = new Random(seed);
            foreach (var first in new[] { table.Files, table.LineOf(8), table.LineOf(11), table.LineOf(WGCathedralTimetable.Squads), table.LineOf(WGCathedralTimetable.Squads + 1) })
            {
                var way = table.Lines[first].Way;
                var group = table with { Lines = table.Lines.Take(table.Stays).Where(line => ReferenceEquals(line.Way, way)).ToArray(), Gaps = Array.Empty<WGTimetableLine>(), Kept = Array.Empty<WGTimetableLine>() };
                foreach (var at in TurnsAbout(group.Lines[0]))
                {
                    if (Lands(plan, at, new Vector2(12f, 24f), random.NextSingle() * MathF.Tau) is not { } ship)
                        continue;

                    var bent = WGTimetableBuilder.Round(plan, group, new[] { ship }, Stands);
                    var wrong = bent.Lines.Zip(group.Lines).SelectMany(pair => Faults(plan, pair.Second, pair.First, new[] { (at, ship) })).Concat(OnOneSpot(group, bent)).ToList();
                    Assert.That(wrong, Is.Empty, $"seed {seed}, lines from {first} on, a ship at {at}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
                    // Only then do they look anywhere but ahead.
                    if (bent.Lines[0].Stops.Any(stop => stop is { Doing: WGDoing.Stand, Facing: not null, Seconds: > 5f }))
                        waits++;
                }
            }
        }

        TestContext.Out.WriteLine($"{waits} groups wait before a ship");
        Assert.That(waits, Is.GreaterThan(Worlds.Length));
    }

    /// <summary>One that there is no way past doesn't keep anybody from going round the next.</summary>
    [Test]
    public void OneShipHidesNoOther()
    {
        foreach (var (seed, plan, table) in Worlds)
        {
            // A file comes in by one road and goes out by another, and is on each of them once.
            var alone = table with { Lines = new[] { table.Lines[table.Files] }, Gaps = Array.Empty<WGTimetableLine>(), Kept = Array.Empty<WGTimetableLine>() };
            var line = alone.Lines[0];
            var road = plan.Roads[0].Line;
            var (at, way) = (road[road.Length * 3 / 5], road[road.Length * 3 / 5 + 3] - road[road.Length * 3 / 5 - 3]);
            var wall = new WGGroundedShip(Matrix3x2.CreateTranslation(-at) * Matrix3x2.CreateRotation(-MathF.Atan2(way.Y, way.X)), Box2.CenteredAround(Vector2.Zero, new Vector2(6f, 400f)));
            var others = plan.Roads[plan.Roads.Length / 2].Line.Where(point => point.Length() > WGCathedralPlanner.RingRadius + 30f && (point - at).Length() > 100f && !wall.Holds(point, 60f));
            var other = others.Select(point => Lands(plan, point, new Vector2(8f, 12f), 0f)).First(ship => ship != null)!.Value;
            var bent = WGTimetableBuilder.Round(plan, alone, new[] { wall, other }, Stands).Lines[0];
            Assert.That(Meets(line, wall) && Meets(line, other), Is.True, $"seed {seed}");
            Assert.That(Meets(bent, wall), Is.True, $"seed {seed}: there is a way past the first");
            Assert.That(Meets(bent, other), Is.False, $"seed {seed}: they walk into the other");
        }

        return;

        static bool Meets(WGTimetableLine line, WGGroundedShip ship) => Enumerable.Range(0, (int) WGTimetableLine.Moving * 2).Any(n => ship.Holds(line.WhereWalked(n / 2.0).At));
    }

    /// <summary>With a ship before the church's door they come in past her, or wait before her until they would have come out.</summary>
    [Test]
    public void AShipBeforeTheDoor([Values(-44f, -48f, -52f, -58f)] float y)
    {
        // The church is the same in all of them, but the files come to it from elsewhere.
        foreach (var (seed, plan, table) in Worlds.Take(3))
        {
            var at = new Vector2(1f, y);
            var ship = new WGGroundedShip(Matrix3x2.CreateTranslation(-at), Box2.CenteredAround(Vector2.Zero, new Vector2(9f, 7f)));
            var bent = WGTimetableBuilder.Round(plan, table, new[] { ship }, Stands);
            var wrong = table.Lines.Zip(bent.Lines).SelectMany(pair => Faults(plan, pair.First, pair.Second, new[] { (at, ship) })).Concat(OnOneSpot(table, bent)).ToList();
            Assert.That(wrong, Is.Empty, $"seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
            Assert.That(bent.Lines[table.Files], Is.Not.SameAs(table.Lines[table.Files]), $"seed {seed}");
        }
    }

    /// <summary>Whoever goes round a ship on the footpath by the Long Road stays behind its hedge: from the road they would be seen to be there once.</summary>
    [Test]
    public void AShipOnTheFootpath([Values(20f, 40f)] float length, [Values(15f, 22f)] float off)
    {
        var worlds = 0;
        foreach (var (seed, plan, table) in Worlds)
        {
            var (index, third) = plan.LongRoad!.Value;
            var hedged = MathF.Sign(WGLongRoad.Side(plan.Roads[index].Walked.First(at => WGLongRoad.IsBy(at, third, WGLongRoad.Sight)), third));
            var at = WGLongRoad.At(third, 1.5f, off * hedged);
            if (Lands(plan, at, new Vector2(length, 20f), -MathF.Atan2(third.Y, third.X)) is not { } ship)
                continue;

            var bent = WGTimetableBuilder.Round(plan, table, new[] { ship }, Stands);
            var wrong = new List<string>();
            var round = 0;
            foreach (var (was, line) in table.Lines.Concat(table.Gaps).Concat(table.Kept).Zip(bent.Lines.Concat(bent.Gaps).Concat(bent.Kept)).Where(pair => !ReferenceEquals(pair.First, pair.Second)))
            {
                round++;
                wrong.AddRange(Faults(plan, was, line, new[] { (at, ship) }));
                for (var t = 0.0; t < WGTimetableLine.Moving; t += 0.5)
                {
                    var place = line.WhereWalked(t).At;
                    if (WGLongRoad.IsBy(place, third, WGLongRoad.Sight) && WGLongRoad.Side(place, third) * hedged < WGCathedralPlanner.HedgeOff)
                        wrong.Add($"line {line.Seed} is {WGLongRoad.Side(place, third) * hedged:0.0} off the road at {place}, {t} s");
                }
            }

            Assert.That(wrong, Is.Empty, $"seed {seed}: {wrong.Count}\n{string.Join('\n', wrong.Take(12))}");
            worlds += round > 0 ? 1 : 0;
        }

        Assert.That(worlds, Is.GreaterThan(Worlds.Length / 2), "there is hardly ever a way round her");
    }

    /// <summary>A ship so large, if there is nothing under her but the road and the ash.</summary>
    private static WGGroundedShip? Lands(WGCathedralPlan plan, Vector2 at, Vector2 size, float turned)
    {
        var ship = new WGGroundedShip(Matrix3x2.CreateTranslation(-at) * Matrix3x2.CreateRotation(turned), Box2.CenteredAround(Vector2.Zero, size));
        return plan.Chapels.All(chapel => (Point(chapel.Centre) - at).Length() > 42f)
               && !plan.Cells.Any(cell => cell.Value is WGCathedralCell.Built or WGCathedralCell.Walk && ship.Holds(Point(cell.Key), 2f)) ? ship : null;
    }

    /// <summary>The points at which a line goes back the way it came.</summary>
    private static IEnumerable<Vector2> TurnsAbout(WGTimetableLine line)
    {
        const float near = 4f;
        // With no stops on it somebody is as far along as they have had time for.
        var walk = new WGTimetableLine(0, line.Way.ToArray(), Array.Empty<WGWayStop>(), 0f);
        return line.Distances.Where(along => along > near && along < line.Length - near && (At(along - near) - At(along + near)).Length() < 0.5f).Select(At).Distinct();

        Vector2 At(float along) => walk.WhereWalked(along / WGTimetableLine.Pace).At;
    }

    /// <summary>Whatever is wrong with a line that has been taken round some ships.</summary>
    private static List<string> Faults(WGCathedralPlan plan, WGTimetableLine was, WGTimetableLine line, IReadOnlyCollection<(Vector2 At, WGGroundedShip Ship)> ships)
    {
        const double look = 0.25, moment = 0.05;
        var wrong = new List<string>();
        if (ReferenceEquals(was, line))
            return wrong;

        // The middle of the way, where nobody cuts a corner, and wherever they walk without a ship.
        var (posts, middle) = (Posts[plan], line.For(line.Seed, 0f, line.Behind));
        var known = Enumerable.Range(0, (int) (WGTimetableLine.Moving / look)).Select(n => was.WhereWalked(n * look).At).ToArray();
        var last = line.WhereWalked(WGTimetableLine.Moving - look).At;
        for (var t = 0.0; t < WGTimetableLine.Moving; t += look)
        {
            var (then, place) = (was.WhereWalked(t), line.WhereWalked(t));
            var (off, step) = ((place.At - then.At).Length(), (place.At - last).Length());
            if (!float.IsFinite(place.At.X + place.At.Y))
                wrong.Add($"line {line.Seed} is nowhere at {t} s");
            if (ships.Any(one => one.Ship.Holds(place.At, 0.3f)))
                wrong.Add($"line {line.Seed} walks into a ship at {place.At}, {t} s");
            if (off > 0.05f && ships.All(one => (one.At - then.At).Length() > Leaves))
                wrong.Add($"line {line.Seed} is {off:0.0} off at {then.At}, {t} s, with no ship near");
            if (off > 0.05f && Bars(plan, posts, Tile(place.At)) is { } bars && known.All(at => (at - place.At).LengthSquared() > 0.4f))
                wrong.Add($"line {line.Seed} goes over {bars} at {place.At}, {t} s");
            // Not across the world.
            if (step is > 1.7f and < 500f)
                wrong.Add($"line {line.Seed} jumps from {last} to {place.At}, {t} s");

            var (before, after) = (middle.WhereWalked(t - moment + WGTimetableLine.Moving), middle.WhereWalked(t + moment));
            var speed = (after.At - before.At).Length() / (float) (moment * 2);
            if (speed < 500f && speed > WGTimetableLine.Pace * (before.Hurries || after.Hurries ? Faster + 0.05f : 1.04f))
                wrong.Add($"line {line.Seed} goes {speed:0.0} at {place.At}, {t} s, {(before.Hurries ? "in a hurry" : "at a walk")}");
            if (then.Hurries)
                wrong.Add($"line {line.Seed} hurries for no ship at {then.At}, {t} s");
            last = place.At;
        }

        return wrong;
    }

    /// <summary>Those who walk together and stand on one spot where they didn't before, or go through one narrow place after another so.</summary>
    private static IEnumerable<string> OnOneSpot(WGCathedralTimetable table, WGCathedralTimetable bent)
    {
        // Two who go down a side aisle have 0.4 between them. The others are in half seconds.
        const float close = 0.35f;
        const int stands = 2, walks = 50;
        foreach (var group in table.Lines.Take(table.Stays).Zip(bent.Lines).Where(pair => !ReferenceEquals(pair.First, pair.Second)).GroupBy(pair => pair.First.Way))
        {
            var (then, now) = (group.Select(pair => Places(pair.First)).ToArray(), group.Select(pair => Places(pair.Second)).ToArray());
            for (var a = 0; a < now.Length; a++)
            for (var b = 0; b < a; b++)
            {
                if (Close(now[a], now[b], true).Count > Close(then[a], then[b], true).Count + stands)
                    yield return $"two of those who walk with line {group.First().First.Seed} stand on one spot, as at {now[a][Close(now[a], now[b], true)[^1]]}";
                if (Close(now[a], now[b], false).Count > Close(then[a], then[b], false).Count + walks)
                    yield return $"two of those who walk with line {group.First().First.Seed} walk on one spot, as at {now[a][Close(now[a], now[b], false)[^1]]}";
            }
        }

        yield break;

        static Vector2[] Places(WGTimetableLine line) => Enumerable.Range(0, (int) WGTimetableLine.Moving * 2).Select(n => line.WhereWalked(n / 2.0).At).ToArray();

        static List<int> Close(Vector2[] one, Vector2[] other, bool still)
        {
            return Enumerable.Range(1, one.Length - 1).Where(n => (one[n] - other[n]).Length() < close && (one[n] - one[n - 1]).Length() < 0.05f == still).ToList();
        }
    }

    private static readonly Dictionary<WGCathedralPlan, HashSet<Vector2i>> Posts = Worlds.ToDictionary(world => world.Plan, world => world.Plan.Fittings.Select(fitting => fitting.Tile).ToHashSet());

    private static Vector2 Point(Vector2i tile) => new(tile.X, tile.Y);

    /// <summary>Rocks, a good deal thicker than they lie.</summary>
    private static bool Stands(Vector2i tile) => WGCathedralSight.Share(tile.X, tile.Y) < 0.01f;

    /// <summary>What is on a tile that nobody can walk over.</summary>
    private static string Bars(WGCathedralPlan plan, HashSet<Vector2i> posts, Vector2i tile)
    {
        // Before the church's front it is open, and through the door as far as the porch.
        var open = tile.Y <= -45 || tile.Y <= -36 && Math.Abs(tile.X) <= (tile.Y < -41 ? 1 : 4);
        if (InChurch(plan, tile) && !open || plan.Chapels.Any(chapel => Math.Abs(chapel.Centre.X - tile.X) <= 12 && Math.Abs(chapel.Centre.Y - tile.Y) <= 12))
            return "a building";
        if (posts.Contains(tile))
            return "a post";
        if (!plan.Cells.TryGetValue(tile, out var cell))
            return Stands(tile) ? "a rock" : null;

        return cell != WGCathedralCell.Grave && Barred.Contains(cell) ? cell.ToString() : null;
    }

    /// <summary>A small world has one file and few people, and is drawn without trouble.</summary>
    [Test]
    public void ASmallWorldHasThemToo()
    {
        for (var seed = 1; seed <= 6; seed++)
        {
            var plan = WGCathedralPlanner.Plan(seed, 128, WGCathedralTestMaps.Maps);
            var table = WGTimetableBuilder.Build(plan, seed);
            Assert.That(table.Lines.Count(line => line.File >= 0), Is.EqualTo(16), $"seed {seed}");
            Assert.That(table.Lines.Count(line => line.File < 0), Is.GreaterThan(12), $"seed {seed}");
        }
    }

    [Test]
    public void SameSeedSameTable()
    {
        var plan = WGCathedralPlanner.Plan(3, Radius, WGCathedralTestMaps.Maps);
        var watch = Stopwatch.StartNew();
        var table = WGTimetableBuilder.Build(plan, 3);
        TestContext.Out.WriteLine($"Drawn in {watch.ElapsedMilliseconds} ms");
        var other = Worlds.First(world => world.Seed == 3).Table;
        for (var i = 0; i < table.Lines.Length; i++)
        {
            Assert.That(table.Lines[i].WhereWalked(100).At, Is.EqualTo(other.Lines[i].WhereWalked(100).At));
        }

        Assert.That(table.Meets, Is.EqualTo(other.Meets));
        Assert.That(table.Greets, Is.EqualTo(other.Greets));
    }
}
