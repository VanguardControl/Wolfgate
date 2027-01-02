using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;

namespace Content.Server._WG.Cathedral.People;

/// <summary>The beadles' rounds: one squad at the church, one at each chapel, and the rest on two roads each.</summary>
public sealed partial class WGTimetableBuilder
{
    /// <summary>Tiles a squad's second pair walks behind its first, the first behind the lantern, and to either side.</summary>
    private const float RankSpacing = 1.7f, RankSide = 0.6f;

    /// <summary>Seconds a chapel's squad stays in the close, and the least a patrol rests in one turn.</summary>
    private const float InTheClose = 10f, PatrolRests = 40f;

    /// <summary>The lines of every squad that can be mustered, a squad after another and its lantern first.</summary>
    private void Patrols(List<WGTimetableLine> lines)
    {
        for (var squad = 0; squad < WGCathedralTimetable.Squads; squad++)
        {
            var lead = squad == 0
                ? AroundTheChurch()
                : squad <= _plan.Chapels.Length
                    ? AfterTheHand(squad - 1)
                    : OnTheRoads(squad - 1 - _plan.Chapels.Length);

            for (var rank = 0; rank < WGCathedralTimetable.SquadSize; rank++)
            {
                var side = rank == 0 ? 0f : rank % 2 == 1 ? RankSide : -RankSide;
                lines.Add(lead.For(lines.Count, side, (rank + 1) / 2 * RankSpacing));
            }
        }
    }

    /// <summary>
    /// Tiles the second two hounds of a pack run behind the first, one of each two behind the other, and to either side of
    /// their way. No two are as far along, or they would stand on one spot where the way turns about.
    /// </summary>
    private const float PackSpacing = 1.5f, PackBehind = 0.6f, PackSide = 0.65f;

    /// <summary>The packs' rounds: two roads each, as the patrols have, on roads and at times of their own.</summary>
    private void Hounds(List<WGTimetableLine> lines)
    {
        for (var pack = 0; pack < WGCathedralTimetable.Packs; pack++)
        {
            var lead = OnTheRoads(WGCathedralTimetable.Squads - 1 - _plan.Chapels.Length + pack * 3);
            for (var n = 0; n < WGCathedralTimetable.PackSize; n++)
            {
                lines.Add(lead.For(lines.Count, n % 2 == 0 ? PackSide : -PackSide, n / 2 * PackSpacing + n % 2 * PackBehind));
            }
        }
    }

    /// <summary>Round the ring as often as the turn has room for, with a rest before the great doors each time.</summary>
    private static WGTimetableLine AroundTheChurch()
    {
        const float south = -MathF.PI / 2f;
        const float circle = MathF.Tau * WGCathedralPlanner.RingRadius;
        var rounds = Math.Max(1, (int) ((WGTimetableLine.Moving - PatrolRests) * WGTimetableLine.Pace / circle));
        var way = new List<WGWayPoint>();
        var ends = new List<int>();
        for (var round = 0; round < rounds; round++)
        {
            for (var third = 0; third < 3; third++)
                Arc(way, south - MathF.Tau * third / 3f, south - MathF.Tau * (third + 1) / 3f);
            ends.Add(way.Count - 1);
        }

        way[^1] = way[0];
        return Rested(way, ends, 0f);
    }

    /// <summary>A chapel's squad: at its door until the hand has left it, then down the road after it, ten seconds in the close, and home.</summary>
    private WGTimetableLine AfterTheHand(int chapel)
    {
        var road = _plan.Roads[_plan.Chapels[chapel].Road];
        var door = Turned(ChapelDoor, _plan.Chapels[chapel]);
        var way = new List<WGWayPoint>();
        var ring = Nearest(road.Line[0], _nodes.Count);
        var home = _places.Where(place => (_nodes[place.Node] - door).LengthSquared() < 1f).Select(place => (int?) place.Node).FirstOrDefault()
            ?? Nearest(road.Line.MinBy(p => (p - door).LengthSquared()), _nodes.Count);
        Route(home, ring, way);
        var close = way.Count - 1;
        Route(ring, home, way);
        Narrow(way);

        var along = WGTimetableLine.Measure(way);
        var rest = (float) WGTimetableLine.Moving - along[^1] / WGTimetableLine.Pace - InTheClose;
        var stops = new[] { new WGWayStop(along[close], InTheClose, WGDoing.Stand), new WGWayStop(along[^1], rest, WGDoing.Stand) };
        var leaves = (chapel + 1) % WGCathedralBreath.Round * WGCathedralBreath.Stroke;
        return new WGTimetableLine(0, way.ToArray(), stops, (float) ((WGTimetableLine.Moving - leaves) % WGTimetableLine.Moving));
    }

    /// <summary>Out along one road to its end and back, round to another and as far out as there is time for.</summary>
    private WGTimetableLine OnTheRoads(int number)
    {
        var count = _plan.Roads.Length;
        var first = _plan.Roads[number % count];
        var second = _plan.Roads[(number + 1 + number / count) % count];
        var way = new List<WGWayPoint>();
        var ends = new List<int>();
        Out(way, first, first.Walked.Length - 1);
        ends.Add(way.Count / 2);
        Arc(way, first.Bearing, second.Bearing);

        // There and back on the second road, and round to where the first began.
        var left = (float) (WGTimetableLine.Moving - PatrolRests) * WGTimetableLine.Pace - WGTimetableLine.Measure(way)[^1]
                   - MathF.Abs((float) Math.IEEERemainder(second.Bearing - first.Bearing, MathF.Tau)) * WGCathedralPlanner.RingRadius;
        var from = way.Count;
        Out(way, second, Math.Clamp((int) (left / 2f) - 4, 3, second.Walked.Length - 1));
        ends.Add(from + (way.Count - from) / 2);
        Arc(way, second.Bearing, first.Bearing);
        way.Add(way[0]);
        ends.Add(way.Count - 1);
        return Rested(way, ends, (float) (number * 0.618 % 1 * WGTimetableLine.Moving));
    }

    /// <summary>Out along a road as far as a point of it, and back.</summary>
    private static void Out(List<WGWayPoint> way, WGCathedralRoad road, int far)
    {
        var there = Enumerable.Range(0, far / 3 * 3 + 1).Where(i => i % 3 == 0 || Turns(road.Walked, i)).Select(i => new WGWayPoint(road.Walked[i], FileSide)).ToArray();
        way.AddRange(there);
        way.AddRange(there.Reverse().Skip(1));
    }

    /// <summary>A way whose rest of the turn is shared out evenly among some of its points.</summary>
    private static WGTimetableLine Rested(List<WGWayPoint> way, List<int> stops, float offset)
    {
        var along = WGTimetableLine.Measure(way);
        var rest = ((float) WGTimetableLine.Moving - along[^1] / WGTimetableLine.Pace) / stops.Count;
        return new WGTimetableLine(0, way.ToArray(), stops.Select(i => new WGWayStop(along[i], rest, WGDoing.Stand)).ToArray(), offset);
    }
}
