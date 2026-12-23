using Content.Shared._WG.SafeZones;

namespace Content.Server._WG.SafeZones;

/// <summary>
/// Fights carried into a safe zone, pair by pair. Two ships that each hit the other outside may go on inside for as long as
/// both keep shooting. A ship hit outside may answer inside, but its answer there makes no fight: whoever only shot at
/// someone who never shot back outside brings no fight in.
/// </summary>
public sealed partial class WGSafeZoneSystem
{
    /// <summary>How far past the edge a ship has to go to have left, so one on the edge doesn't end a fight by drifting, in metres.</summary>
    private const float LeaveMargin = 50f;

    /// <summary>How many times a ship's shots may stray onto the station in one fight, counted once a second at most.</summary>
    private const int MaxStrays = 6;

    private readonly Dictionary<(EntityUid First, EntityUid Second), Fight> _fights = new();
    private TimeSpan _fightLapse;

    /// <summary>What two ships have done to each other.</summary>
    private sealed class Fight(EntityUid first, EntityUid second)
    {
        public readonly Side First = new(first);
        public readonly Side Second = new(second);

        /// <summary>Each hit the other outside the zones, so both may go on inside.</summary>
        public bool Open;

        public bool Has(EntityUid ship) => First.Ship == ship || Second.Ship == ship;
        public Side Own(EntityUid ship) => First.Ship == ship ? First : Second;
        public Side Other(EntityUid ship) => First.Ship == ship ? Second : First;
    }

    /// <summary>One ship's part in a fight.</summary>
    private sealed class Side(EntityUid ship)
    {
        public readonly EntityUid Ship = ship;

        /// <summary>When it last hit the other, or fired in a zone while the fight was on.</summary>
        public TimeSpan? Last;

        /// <summary>It has been seen inside a zone during the fight, so going out again ends it.</summary>
        public bool Entered;

        /// <summary>How often it has hit the station.</summary>
        public int Strays;
    }

    private static (EntityUid, EntityUid) Pair(EntityUid one, EntityUid other)
    {
        return one.CompareTo(other) < 0 ? (one, other) : (other, one);
    }

    /// <summary>Remembers that a ship hit another with both outside the zones. Once each has, they are fighting.</summary>
    private void NoteHitOutside(EntityUid shooter, EntityUid target)
    {
        var pair = Pair(shooter, target);
        if (!_fights.TryGetValue(pair, out var fight) || IsOver(fight))
        {
            if (_fights.Count > 64)
                PruneFights();

            _fights[pair] = fight = new Fight(pair.Item1, pair.Item2);
        }

        fight.Own(shooter).Last = _timing.CurTime;
        fight.Open |= IsRecent(fight.Other(shooter));
    }

    /// <summary>
    /// Whether a ship's fire is part of a fight it carried in, or its answer to a hit it took outside. Fire at nobody in
    /// particular passes if any of its fights is on; a hit only for the ship it hit.
    /// </summary>
    private bool FightsOn(EntityUid ship, EntityUid? target)
    {
        var fights = false;
        foreach (var (pair, fight) in _fights)
        {
            if (!fight.Has(ship) || target is { } struck && !fight.Has(struck))
                continue;

            if (IsOver(fight))
            {
                _fights.Remove(pair);
                continue;
            }

            if (!fight.Open)
            {
                // Only the other's hit gives it the right to answer, and answering doesn't make this a fight.
                fights |= IsRecent(fight.Other(ship));
                continue;
            }

            fight.Own(ship).Last = _timing.CurTime;
            fight.First.Entered |= IsInside(fight.First.Ship, 0f);
            fight.Second.Entered |= IsInside(fight.Second.Ship, 0f);
            fights = true;
        }

        return fights;
    }

    /// <summary>Whether a hit on the station is one of the few that may stray from a fight.</summary>
    private bool IsStray(EntityUid ship)
    {
        foreach (var fight in _fights.Values)
        {
            if (fight.Open && fight.Has(ship) && !IsOver(fight))
                return ++fight.Own(ship).Strays <= MaxStrays;
        }

        return false;
    }

    /// <summary>Whether two ships were in a fight until just now, without counting anything as a shot.</summary>
    private bool WereFighting(EntityUid ship, EntityUid? other)
    {
        return other is { } opponent && _fights.TryGetValue(Pair(ship, opponent), out var fight) && fight.Open && !IsOver(fight);
    }

    /// <summary>
    /// Whether a fight is over: a ship is gone, or has gone out of the zone again, or one of them has stopped shooting. A hit
    /// that was never returned is forgotten in the same time.
    /// </summary>
    private bool IsOver(Fight fight)
    {
        if (TerminatingOrDeleted(fight.First.Ship) || TerminatingOrDeleted(fight.Second.Ship))
            return true;

        return fight.Open
            ? !IsRecent(fight.First) || !IsRecent(fight.Second) || HasLeft(fight.First) || HasLeft(fight.Second)
            : !IsRecent(fight.First) && !IsRecent(fight.Second);
    }

    private bool IsRecent(Side side)
    {
        return side.Last is { } last && _timing.CurTime - last < _fightLapse;
    }

    private bool HasLeft(Side side)
    {
        return side.Entered && !IsInside(side.Ship, LeaveMargin);
    }

    private bool IsInside(EntityUid ship, float margin)
    {
        return FindZone(Transform(ship).MapUid, Centre(ship), margin) != null;
    }

    private void PruneFights()
    {
        foreach (var (pair, fight) in _fights)
        {
            if (IsOver(fight))
                _fights.Remove(pair);
        }
    }

    private void OnFightLapse(float seconds)
    {
        _fightLapse = TimeSpan.FromSeconds(float.IsFinite(seconds) ? Math.Clamp(seconds, 0f, 3600f) : SafeZoneCVars.FightLapse.DefaultValue);
    }
}
