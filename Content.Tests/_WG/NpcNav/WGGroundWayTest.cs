using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcNav;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Tests._WG.NpcNav;

/// <summary>How many steps it is round the ships on a planet's ground, held against walking every way there is.</summary>
[TestFixture]
[TestOf(typeof(WGGroundWay))]
public sealed class WGGroundWayTest
{
    private const int Reach = 70;

    private static readonly Func<int, int, bool>[] Shapes =
    {
        (_, _) => true,
        (x, y) => x is > 6 and < 13 || y is > 4 and < 9,
        (x, y) => x < 7 || y < 4 || y > 9,
        (x, y) => x < 3 || y < 3 || x > 16 || y > 10,
        (x, y) => Math.Abs(y - 7) <= x / 3,
    };

    private static WGHullOutline Ship(Random random)
    {
        var shape = Shapes[random.Next(Shapes.Length)];
        var size = new Vector2i(random.Next(3, 26), random.Next(3, 18));
        var deck = new List<Vector2i>();
        for (var x = 0; x < size.X; x++)
        for (var y = 0; y < size.Y; y++)
        {
            if (shape(x, y))
                deck.Add(new Vector2i(x - size.X / 2, y - size.Y / 2));
        }

        var toGround = Matrix3x2.CreateRotation(random.NextSingle() * MathF.Tau)
            * Matrix3x2.CreateTranslation(random.NextSingle() * 50 - 25, random.NextSingle() * 50 - 25);
        Matrix3x2.Invert(toGround, out var toShip);
        return new WGHullOutline(deck, toGround, toShip);
    }

    /// <summary>Steps to the goal from every tile within reach that has a way to it.</summary>
    private static Dictionary<Vector2i, int> Walk(List<WGHullOutline> ships, Vector2 to, float range)
    {
        var found = new Dictionary<Vector2i, int>();
        var next = new Queue<Vector2i>();
        var goal = to.Floored();
        for (var x = -Reach; x <= Reach; x++)
        for (var y = -Reach; y <= Reach; y++)
        {
            var tile = new Vector2i(x, y);
            var open = ships.All(ship => ship.Room(tile) == WGHullRoom.Open);
            if (open && Vector2.Distance(tile + new Vector2(0.5f), to) <= range || tile == goal && !ships.Any(ship => ship.IsUnder(to)))
            {
                found[tile] = 0;
                next.Enqueue(tile);
            }
        }

        while (next.TryDequeue(out var tile))
        {
            foreach (var step in new Vector2i[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var to2 = tile + step;
                if (Math.Abs(to2.X) > Reach || Math.Abs(to2.Y) > Reach || ships.Any(ship => ship.Room(to2) != WGHullRoom.Open)
                    || !found.TryAdd(to2, found[tile] + 1))
                    continue;

                next.Enqueue(to2);
            }
        }

        return found;
    }

    [Test]
    public void StepsAreAsManyAsItTakes()
    {
        var random = new Random(4);
        var shut = 0;
        var round = 0;
        for (var run = 0; run < 300; run++)
        {
            var ships = Enumerable.Range(0, random.Next(1, 4)).Select(_ => Ship(random)).ToList();
            // Every other one goes from one side of the ships to the other.
            var across = run % 2 == 0;
            var from = across
                ? new Vector2(random.NextSingle() * 20 - 45, random.NextSingle() * 24 - 12)
                : new Vector2(random.NextSingle() * 90 - 45, random.NextSingle() * 90 - 45);
            var to = across
                ? new Vector2(random.NextSingle() * 20 + 25, random.NextSingle() * 24 - 12)
                : new Vector2(random.NextSingle() * 90 - 45, random.NextSingle() * 90 - 45);
            var range = random.Next(3) * 0.8f + 0.2f;
            var way = new WGGroundWay(EntityUid.Invalid, from, to, ships);
            var start = from.Floored();
            var walked = Walk(ships, to, range);
            var measured = way.Measure(range);
            var open = ships.All(ship => ship.Room(start) == WGHullRoom.Open);
            if (!open)
                continue;

            Assert.That(measured, Is.EqualTo(walked.ContainsKey(start)), $"Run {run}: whether there is a way at all.");
            if (!measured)
            {
                shut++;
                continue;
            }

            // With every ship measured, the count is right to the step, but for the last steps within a longer range.
            var all = ships.All(ship => way.Around is { } around && around.Contains(ship.Box));
            var slack = range < 0.5f ? 0 : (int) MathF.Ceiling(range * 2);
            foreach (var (tile, steps) in walked)
            {
                var counted = way.Steps(tile);
                if (counted > steps + slack || all && counted < steps)
                    Assert.Fail($"Run {run}: {counted} steps were counted from {tile}, and it takes {steps}.");
            }

            var straight = Math.Abs(start.X - to.Floored().X) + Math.Abs(start.Y - to.Floored().Y);
            if (way.Steps(start) > straight)
                round++;
        }

        Assert.That(shut, Is.GreaterThan(5), "No goal lay out of reach under a ship.");
        Assert.That(round, Is.GreaterThan(30), "Hardly any way led round a ship.");
    }

    /// <summary>A ship too large to be measured with the others may close the way among the tiles measured, though there is one past her.</summary>
    [Test]
    public void AShipLeftOutOfTheCount()
    {
        var near = Block(new Box2i(0, 0, 100, 40));
        var large = Block(new Box2i(-121, -40, -1, 80));
        var way = new WGGroundWay(EntityUid.Invalid, new Vector2(-150.5f, 20.5f), new Vector2(150.5f, 20.5f), new List<WGHullOutline> { near, large });
        Assert.Multiple(() =>
        {
            Assert.That(way.Around!.Value.Contains(large.Box), Is.False, "Precondition: she is left out.");
            Assert.That(way.Measure(0.5f), Is.True, "There is a way past her.");
            Assert.That(way.Bars((-122, 20), (-121, 20), out _), Is.True, "She is walked through.");
            Assert.That(way.Bars((-2, -40), (-2, -39), out _), Is.True, "She is walked through where the tiles are measured.");
        });

        WGHullOutline Block(Box2i box)
        {
            var deck = new List<Vector2i>();
            for (var x = box.Left; x < box.Right; x++)
            for (var y = box.Bottom; y < box.Top; y++)
                deck.Add(new Vector2i(x, y));
            return new WGHullOutline(deck, Matrix3x2.Identity, Matrix3x2.Identity);
        }
    }

    /// <summary>Where a ship leaves room and where she doesn't, for one lying square with the ground.</summary>
    [Test]
    public void RoomBesideAShip()
    {
        var deck = new List<Vector2i> { (0, 0), (1, 0), (2, 0) };
        var ship = new WGHullOutline(deck, Matrix3x2.CreateTranslation(10.3f, 5), Matrix3x2.CreateTranslation(-10.3f, -5));
        Assert.Multiple(() =>
        {
            Assert.That(ship.Room((11, 5)), Is.EqualTo(WGHullRoom.Under));
            Assert.That(ship.Room((13, 5)), Is.EqualTo(WGHullRoom.Tight), "0.2 tiles from her end.");
            Assert.That(ship.Room((9, 5)), Is.EqualTo(WGHullRoom.Open), "0.8 tiles from her end.");
            Assert.That(ship.Room((11, 6)), Is.EqualTo(WGHullRoom.Open), "Half a tile from her side.");
            Assert.That(ship.IsUnder(new Vector2(10.4f, 5.9f)), Is.True);
            Assert.That(ship.IsUnder(new Vector2(10.2f, 5.9f)), Is.False);
        });
    }

    /// <summary>Whoever stands too close to a ship may go along her side, and nobody else may come there.</summary>
    [Test]
    public void OutOfATightPlace()
    {
        var deck = new List<Vector2i> { (0, 0), (0, 1), (0, 2) };
        var ship = new WGHullOutline(deck, Matrix3x2.CreateTranslation(0.3f, 0), Matrix3x2.CreateTranslation(-0.3f, 0));
        var way = new WGGroundWay(EntityUid.Invalid, new Vector2(1.4f, 1.5f), new Vector2(8.5f, 1.5f), new List<WGHullOutline> { ship });
        Assert.Multiple(() =>
        {
            Assert.That(way.Measure(0.5f), Is.True);
            Assert.That(way.Bars((1, 1), (1, 2), out var tight), Is.False);
            Assert.That(tight, Is.True);
            Assert.That(way.Bars((1, 1), (2, 1), out _), Is.False);
            Assert.That(way.Bars((2, 1), (1, 1), out _), Is.True);
            Assert.That(way.Bars((1, 1), (0, 1), out _), Is.True);
        });
    }
}
