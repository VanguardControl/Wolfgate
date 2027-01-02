using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.World;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.Tests._WG.Cathedral;

/// <summary>A ship that falls on the Shard comes down where she is in nobody's way, and so does every piece of her.</summary>
[TestFixture]
[TestOf(typeof(WGCastawayGround))]
public sealed class WGCastawayGroundTest
{
    private static readonly List<Box2> None = new();

    /// <summary>The smallest of the crash starts' hulls, a common one and the longest, by width and length.</summary>
    private static readonly Vector2 Small = new(8f, 16f), Common = new(19f, 27f), Longest = new(23f, 50f);

    private static RobustRandom Random(int seed)
    {
        var random = new RobustRandom();
        random.SetSeed(seed);
        return random;
    }

    private static Vector2 Facing(int quarter) => new Angle(Math.PI / 2 * quarter).ToWorldVec();

    private static Box2 Needs(Vector2 from, Vector2 hull, Vector2 facing)
    {
        var corners = WGCastawayGround.Needs(from, hull, facing);
        return new Box2(corners.Min(at => at.X), corners.Min(at => at.Y), corners.Max(at => at.X), corners.Max(at => at.Y));
    }

    /// <summary>What the plan has on the ground that a hull needs, each tile of it.</summary>
    private static IEnumerable<WGCathedralCell> Meets(WGCathedralPlan plan, Box2 needs)
    {
        for (var x = (int) MathF.Ceiling(needs.Left); x < MathF.Floor(needs.Right); x++)
        for (var y = (int) MathF.Ceiling(needs.Bottom); y < MathF.Floor(needs.Top); y++)
        {
            if (plan.Cells.TryGetValue(new Vector2i(x, y), out var cell))
                yield return cell;
        }
    }

    /// <summary>
    /// Whichever way she faces she meets nothing that somebody built or lies buried in. Most need not so much as cross a path. The longest may touch the
    /// edge of a road or of the Convoy's way where a world has no more room.
    /// </summary>
    [Test]
    public void SheFallsInTheOpen([Range(0, 3)] int quarter)
    {
        var random = Random(quarter);
        for (var seed = 1; seed <= 20; seed++)
        {
            var plan = WGCathedralPlanner.Plan(seed, 320, WGCathedralTestMaps.Maps);
            foreach (var hull in new[] { Small, Common, Longest })
            {
                var (from, cost) = WGCastawayGround.Find(plan, random, hull, Facing(quarter), None);
                var met = Meets(plan, Needs(from, hull, Facing(quarter))).Select(WGCastawayGround.Worth).ToList();
                Assert.That(met, Has.None.EqualTo(WGCastawayGround.Dear), $"Seed {seed}, {hull}, from {from}.");
                Assert.That(met.Count(worth => worth > 1), Is.LessThan(hull == Longest ? 15 : 1), $"Seed {seed}, {hull}, from {from}.");
                Assert.That(from.Length() + hull.Length() / 2f, Is.LessThan(320f), "She is let go over the edge.");
                if (hull != Longest)
                    Assert.That(cost, Is.Zero, $"Seed {seed}, {hull}, from {from}.");
            }
        }
    }

    /// <summary>A small world has a path everywhere. She falls on one sooner than on a house or a grave.</summary>
    [Test]
    public void WhereThereIsNoRoomSheFallsOnAPath()
    {
        var random = Random(1);
        for (var seed = 1; seed <= 40; seed++)
        {
            var plan = WGCathedralPlanner.Plan(seed, 128, WGCathedralTestMaps.Maps);
            foreach (var hull in new[] { Small, Common })
            {
                var (from, cost) = WGCastawayGround.Find(plan, random, hull, Facing(0), None);
                var met = Meets(plan, Needs(from, hull, Facing(0))).Select(WGCastawayGround.Worth);
                Assert.That(cost, Is.Positive, $"Seed {seed} has room for {hull} at {from}.");
                Assert.That(met, Has.None.EqualTo(WGCastawayGround.Dear), $"Seed {seed}, {hull}, from {from}.");
            }
        }
    }

    /// <summary>A ship that is there already isn't fallen on.</summary>
    [Test]
    public void SheKeepsOffOtherShips()
    {
        var random = Random(1);
        var plan = WGCathedralPlanner.Plan(3, 320, WGCathedralTestMaps.Maps);
        var ships = new List<Box2>();
        for (var ship = 0; ship < 12; ship++)
        {
            var (from, _) = WGCastawayGround.Find(plan, random, Small, Facing(0), ships);
            var needs = Needs(from, Small, Facing(0));
            Assert.That(ships.Any(other => other.Intersects(needs)), Is.False, $"The ship let go at {from} falls on another.");
            ships.Add(Box2.CenteredAround(from + Facing(0) * WGCastawayGround.Glides, Small));
        }
    }
}
