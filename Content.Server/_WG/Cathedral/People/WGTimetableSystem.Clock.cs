using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Ghost;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.People;

/// <summary>What time it is for those who walk by the timetable: they can be late, stand still, or walk on where a bell should have been.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>How far into the turn everyone is at a time, strokes left out.</summary>
    public static double Walked(WGTimetableComponent table, TimeSpan when) => ClockOf(table).Walked(when);

    /// <summary>The table's own time, as a visitor's client is told it.</summary>
    private static WGTimetableClock ClockOf(WGTimetableComponent table) => new(table.Late, table.Stopped, table.NoBell);

    /// <summary>Where a line is at a time, or somebody who walks so many seconds behind it.</summary>
    public WGTimetablePlace Where(WGTimetableComponent table, int line, TimeSpan when, double behind = 0)
    {
        if (table.Waits.Count == 0 || !table.Waits.TryGetValue(table.Table!.SquadOf(line), out var waits))
            return table.Table!.Lines[line].WhereWalked((Walked(table, when) - behind + WGTimetableLine.Moving) % WGTimetableLine.Moving);

        // They stand with their faces to what they won't go into.
        var place = table.Table.Lines[line].WhereWalked(waits);
        return place with { Doing = WGDoing.Stand, Facing = -place.Facing };
    }

    /// <summary>
    /// Where a squad's round is now, from the middle of the church, whether or not the squad waits for it. As it was drawn it
    /// keeps to the road, whatever ship they have to go round there.
    /// </summary>
    public static Vector2 OnRound(WGTimetableComponent table, int squad, TimeSpan now, bool drawn = false)
    {
        return LeadOf(table, squad, drawn).WhereWalked(Walked(table, now)).At;
    }

    /// <summary>Where a squad stands and waits for its round to come back to it, or where that is on the road. Null if it doesn't wait.</summary>
    public static Vector2? WaitsAt(WGTimetableComponent table, int squad, bool drawn = false)
    {
        return table.Waits.TryGetValue(squad, out var waits) ? LeadOf(table, squad, drawn).WhereWalked(waits).At : null;
    }

    private static WGTimetableLine LeadOf(WGTimetableComponent table, int squad, bool drawn)
    {
        var lines = drawn && table.Drawn is { } first ? first : table.Table!;
        return lines.Lines[lines.LineOf(squad)];
    }

    /// <summary>Has a squad wait where its round is now, or go on with it.</summary>
    public void Wait(WGTimetableComponent table, int squad, bool waits)
    {
        if (waits)
            table.Waits[squad] = Walked(table, _timing.CurTime);
        else
            table.Waits.Remove(squad);
    }

    /// <summary>Where somebody would be at a time who is as late as they are now.</summary>
    private WGTimetablePlace Where(WGTimetableComponent table, WGTimetableWalkerComponent walker, TimeSpan when)
    {
        return Where(table, walker.Line, when, walker.Behind);
    }

    /// <summary>Whether somebody of the timetable is on their way somewhere, whatever keeps them for the moment.</summary>
    public bool IsOnTheWay(EntityUid uid)
    {
        return TryComp<WGTimetableWalkerComponent>(uid, out var walker) && !walker.Lost && TryComp<WGTimetableComponent>(walker.Ground, out var table)
               && table.Table != null && Where(table, walker, _timing.CurTime).Doing == WGDoing.Walk;
    }

    /// <summary>Has everyone stop where they are. From then on all of them are late by as long.</summary>
    public void Stop(Entity<WGTimetableComponent> ground, TimeSpan time)
    {
        var now = _timing.CurTime;
        ground.Comp.Stopped ??= Walked(ground.Comp, now);
        if (ground.Comp.StopUntil < now + time)
            ground.Comp.StopUntil = now + time;
        HandOut(ground, now);
    }

    /// <summary>The same, and they go down on their knees.</summary>
    public void Kneel(Entity<WGTimetableComponent> ground, TimeSpan time)
    {
        Stop(ground, time);
        ground.Comp.KneelUntil = _timing.CurTime + time;
    }

    /// <summary>Minds the table's own time: a stroke that nobody rings for, and the end of a stop.</summary>
    private void Keep(WGTimetableComponent table, TimeSpan now)
    {
        if (WGCathedralBreath.At(now) >= WGCathedralBreath.Stroke - 0.5 && !_chapels.Kept(WGCathedralChapelKind.Belfry))
            table.NoBell = WGCathedralBreath.Count(now);

        if (table.Stopped is not { } stopped || table.Still || now < table.StopUntil)
            return;

        table.Stopped = null;
        table.Late = 0;
        table.Late = (Walked(table, now) - stopped + WGTimetableLine.Moving) % WGTimetableLine.Moving;
    }

    /// <summary>With no chapel left to the Choir they stand in the road with their eyes open.</summary>
    private void OnStill(ref WGCathedralStillEvent args)
    {
        if (!TryComp<WGTimetableComponent>(args.Ground, out var table) || table.Table == null)
            return;

        table.Still = args.Still;
        if (args.Still)
            table.Stopped ??= Walked(table, _timing.CurTime);
        SetAwake((args.Ground, table), args.Still);
    }

    /// <summary>Has the nearest person leave their line for good, for another job. Null if nobody within range is free or can appear unseen.</summary>
    public EntityUid? TakeNear(Entity<WGTimetableComponent> ground, Vector2 from, float within)
    {
        if (CallNear(ground, from, within) is not { } uid)
            return null;

        Release((uid, Comp<WGTimetableWalkerComponent>(uid)));
        SetEyes(uid, ground.Comp.Awake);
        return uid;
    }

    /// <summary>Has the nearest person step out of their line. They find it again once nothing troubles them (<see cref="Trouble"/>). Null as for <see cref="TakeNear"/>.</summary>
    public EntityUid? CallNear(Entity<WGTimetableComponent> ground, Vector2 from, float within)
    {
        if (ground.Comp.Table is not { } table || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var now = _timing.CurTime;
        var walked = Walked(ground, now);
        var near = Enumerable.Range(0, table.Beadles)
            .Where(line => !ground.Comp.Gone[line])
            .Select(line => (Line: line, Place: table.Lines[line].WhereWalked(walked)))
            .Where(one => one.Place.Doing != WGDoing.Home && (one.Place.At - from).Length() < within)
            .OrderBy(one => (one.Place.At - from).LengthSquared());
        foreach (var (line, place) in near)
        {
            var body = ground.Comp.Bodies[line];
            if (body is { } known && !TerminatingOrDeleted(known) && Transform(known).MapUid == ground.Owner)
            {
                if (!TryComp<WGTimetableWalkerComponent>(known, out var there) || there.Lost)
                    continue;
            }
            // Carried off, or in the crypts: whoever has them there would see them go.
            else if (body is { } gone && !TerminatingOrDeleted(gone) && Transform(gone).MapUid != ground.Comp.Away)
            {
                continue;
            }
            else
            {
                if (!IsUnseen(place.At) || InShip(ground, place.At))
                    continue;

                body = Bring(ground, line, new EntityCoordinates(ground, layer.Centre + place.At));
            }

            if (body is not { } uid || !TryComp<WGTimetableWalkerComponent>(uid, out var walker))
                continue;

            Lose((uid, walker));
            return uid;
        }

        return null;
    }

    /// <summary>Takes one of the beadles off the world whom nobody is near, those who were mustered last first. False if there is none.</summary>
    public bool Spend(Entity<WGTimetableComponent> ground)
    {
        var table = ground.Comp;
        for (var squad = table.Mustered - 1; squad >= 0; squad--)
        {
            var first = table.Table!.LineOf(squad);
            for (var line = first + WGCathedralTimetable.SquadSize - 1; line >= first; line--)
            {
                if (table.Sent.Contains(squad) || !IsAway(ground, line))
                    continue;

                if (table.Bodies[line] is { } body)
                    QueueDel(body);
                table.Bodies[line] = null;
                table.Gone[line] = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether something could come or go at a place on any level of the Shard without any player seeing it.</summary>
    public bool IsUnseen(MapCoordinates at)
    {
        foreach (var (_, mob, outside) in _world.Present())
        {
            var here = _transform.GetMapCoordinates(outside);
            if (here.MapId == at.MapId && !HasComp<GhostComponent>(mob) && !_eyes.IsUnseen(outside, at.Position - here.Position))
                return false;
        }

        return true;
    }

    /// <summary>Whether a player is within so many tiles of a place on any level of the Shard.</summary>
    public bool Seen(MapCoordinates at, float range)
    {
        foreach (var (_, mob, outside) in _world.Present())
        {
            var here = _transform.GetMapCoordinates(outside);
            if (here.MapId == at.MapId && (here.Position - at.Position).Length() <= range && !HasComp<GhostComponent>(mob))
                return true;
        }

        return false;
    }
}
