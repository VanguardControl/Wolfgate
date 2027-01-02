using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Planets.Bounds;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.World;

/// <summary>
/// Where a ship that falls on the Shard is in nobody's way. She glides the way she faces as she falls, breaks where she comes down, and her pieces slide
/// on, so the whole length of that has to be open country.
/// </summary>
public static class WGCastawayGround
{
    /// <summary>Tiles that she glides, that her pieces slide on from there, and that they go to either side of her.</summary>
    public const float Glides = 15f, Slides = 22f, Strays = 13f;

    /// <summary>Places that are looked at, and how far out she comes down, as shares of the world's radius.</summary>
    private const int Tries = 2000;
    private const float Nearest = 0.5f, Farthest = 0.8f;

    /// <summary>What it costs to fall on something that somebody made.</summary>
    public const int Dear = 100;

    /// <summary>
    /// Where to let go of a hull of this width and length, from the plan's middle, and what it costs to have her fall there: nothing where there is room
    /// for her. The ships are the boxes of those that are on the ground already.
    /// </summary>
    public static (Vector2 From, int Cost) Find(WGCathedralPlan plan, IRobustRandom random, Vector2 hull, Vector2 facing, List<Box2> ships)
    {
        var (best, least) = (Vector2.Zero, int.MaxValue);
        for (var i = 0; i < Tries && least > 0; i++)
        {
            var from = random.NextAngle().ToVec() * plan.Radius * random.NextFloat(Nearest, Farthest) - facing * Glides;
            if (from.Length() + hull.Length() / 2f + WGPlanetBoundsSystem.HullMargin > plan.Radius)
                continue;

            var cost = Cost(plan, from, hull, facing, ships, least);
            if (cost < least)
                (best, least) = (from, cost);
        }

        return (best, least);
    }

    /// <summary>The ground that a hull needs to fall on if she is let go of here: its corners, in order round it.</summary>
    public static Vector2[] Needs(Vector2 from, Vector2 hull, Vector2 facing)
    {
        var (start, end) = (from + facing * (Glides - hull.Y / 2f), from + facing * (Glides + hull.Y / 2f + Slides));
        var side = new Vector2(-facing.Y, facing.X) * (hull.X / 2f + Strays);
        return new[] { start - side, start + side, end + side, end - side };
    }

    /// <summary>What is on the ground that she needs, counted no further than to a limit.</summary>
    private static int Cost(WGCathedralPlan plan, Vector2 from, Vector2 hull, Vector2 facing, List<Box2> ships, int limit)
    {
        var corners = Needs(from, hull, facing);
        if (corners.Any(corner => corner.Length() > plan.Radius))
            return int.MaxValue;

        var box = new Box2(corners.Min(at => at.X), corners.Min(at => at.Y), corners.Max(at => at.X), corners.Max(at => at.Y));
        var cost = ships.Count(ship => ship.Intersects(box)) * Dear * 10;
        var (across, along) = (corners[1] - corners[0], corners[2] - corners[1]);
        var (wide, far) = ((int) across.Length(), (int) along.Length());
        // First the white squares of a chessboard, then the black ones: most places are turned down at half the work.
        for (var half = 0; half < 2; half++)
        for (var y = 0; y <= far && cost < limit; y++)
        for (var x = y + half & 1; x <= wide; x += 2)
        {
            if (plan.Cells.TryGetValue((corners[0] + across * x / wide + along * y / far).Floored(), out var cell))
                cost += Worth(cell);
        }

        return cost;
    }

    /// <summary>What it costs to have a wreck lie on a tile of this kind.</summary>
    public static int Worth(WGCathedralCell cell)
    {
        return cell switch
        {
            WGCathedralCell.Tree or WGCathedralCell.Sapling or WGCathedralCell.Reeds => 0,
            WGCathedralCell.Path or WGCathedralCell.Hedge => 1,
            // People go round a wreck. The Convoy can't.
            WGCathedralCell.Track or WGCathedralCell.Rut or WGCathedralCell.Road or WGCathedralCell.Verge or WGCathedralCell.Bridge or WGCathedralCell.Marsh => 10,
            _ => Dear,
        };
    }
}
