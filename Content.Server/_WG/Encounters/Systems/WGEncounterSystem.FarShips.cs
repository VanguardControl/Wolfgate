using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Robust.Shared.Player;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>
/// Real ships with nobody near that can't go back to simulation: which of them fly on and which are left to sleep as
/// they stand, and the end of an encounter whose ships have slept for long.
/// </summary>
public sealed partial class WGEncounterSystem
{
    private TimeSpan _sleepLimit;
    private readonly HashSet<EntityUid> _simulated = new();

    private void InitializeFarShips()
    {
        Subs.CVar(_config, EncountersCVars.SleepMinutes, value => _sleepLimit = TimeSpan.FromMinutes(value), true);
        SubscribeLocalEvent<WGFarShipEvent>(OnFarShip);
        SubscribeLocalEvent<WGCrewOrderedEvent>(OnCrewOrdered);
    }

    private void OnCrewOrdered(ref WGCrewOrderedEvent args)
    {
        if (TryGetShip(args.Grid, out _, out var ship))
            ship.Ordered = true;
    }

    private void OnFarShip(ref WGFarShipEvent args)
    {
        if (args.FliesOn)
            return;

        // A ship an admin crewed is in no encounter, and carries out its orders first.
        args.FliesOn = TryGetShip(args.Grid, out var encounter, out var ship)
            ? FliesOn(encounter, ship)
            : _objectives.IsUnderWay(args.Grid);
    }

    /// <summary>The encounter a grid is a ship of, and what it knows of that ship.</summary>
    private bool TryGetShip(EntityUid grid, out Entity<WGEncounterComponent> encounter, [NotNullWhen(true)] out WGEncounterShipState? ship)
    {
        encounter = default;
        ship = null;
        if (!TryComp<WGEncounterGridComponent>(grid, out var marker) || !TryComp<WGEncounterComponent>(marker.Encounter, out var comp)
            || !comp.Ships.TryGetValue(marker.Key, out ship))
            return false;

        encounter = (marker.Encounter, comp);
        return true;
    }

    /// <summary>
    /// Whether an encounter's ship flies on with nobody near: players were lately at one of the encounter's ships, or
    /// will miss this one, or whoever runs the encounter needs it to.
    /// </summary>
    private bool FliesOn(Entity<WGEncounterComponent> encounter, WGEncounterShipState ship)
    {
        if (ship.Building)
            return true;

        foreach (var other in encounter.Comp.Ships.Values)
        {
            if (FoughtPlayersLately(other) || other.Grid != ship.Grid && _stasis.HasCompany(other.Grid))
                return true;
        }

        if (encounter.Comp.Resolution == null && HasBusiness(encounter, ship))
            return true;

        var ev = new WGEncounterLeftAloneEvent(encounter);
        RaiseLocalEvent(encounter, ref ev, true);
        return ev.FliesOn;
    }

    /// <summary>Whether a running encounter's ship is at something that has to go on with nobody near.</summary>
    private bool HasBusiness(WGEncounterComponent encounter, WGEncounterShipState ship)
    {
        // An untouched one is soon simulated instead, and flies its orders then.
        if (encounter.Pinned || ship.Simulable || ship.Ordered && _objectives.IsUnderWay(ship.Grid))
            return true;

        // Paused, its crew couldn't call for help.
        if (ship.Distress && ship.AdriftSince != null)
            return true;

        // Both of these are on their way to a player ship, or about to pick one.
        if (encounter.Begun && (ship.Extort is { Phase: WGExtortPhase.Roam or WGExtortPhase.Close }
                || ship.Abduct is { Phase: WGAbductPhase.Roam or WGAbductPhase.Close }))
            return true;

        // Goods on their way to a station get there. A run in a fight sleeps, and goes on once the fight is long over.
        if (encounter.Manifest != null && encounter.Stops.Count > 0 && !encounter.Ships.Values.Any(FoughtLately))
            return true;

        // Sent after people, all of its ships fly. One escorting a ship that is simulated, or soon will be, keeps up with it.
        _simulated.Clear();
        foreach (var other in encounter.Ships.Values)
        {
            if (_objectives.HasOrderFor(other.Grid, other.Group, _playerGrids))
                return true;
            if (other.Virtual || other.Simulable)
                _simulated.Add(other.Grid);
        }

        return _objectives.HasOrderFor(ship.Grid, ship.Group, _simulated);
    }

    /// <summary>Whether a ship fought players within the combat grace, and not only other NPC ships.</summary>
    private bool FoughtPlayersLately(WGEncounterShipState ship)
    {
        return ship.LastFoughtPlayers is { } fought && _timing.CurTime - fought < _combatGrace;
    }

    /// <summary>Whether an attacker is a player, a ship with players aboard or a player's own ship.</summary>
    private bool ComesFromPlayers(EntityUid attacker)
    {
        return HasComp<ActorComponent>(attacker) || _playerGrids.Contains(attacker) || HasComp<ShuttleDeedComponent>(attacker);
    }

    /// <summary>Whether all of an encounter's ships have been in stasis for this long, at least one of them under way when it went in.</summary>
    private bool AreShipsAsleep(WGEncounterComponent encounter, TimeSpan atLeast)
    {
        var underWay = false;
        foreach (var ship in encounter.Ships.Values)
        {
            if (TerminatingOrDeleted(ship.Grid))
                continue;

            if (_stasis.SleepTime(ship.Grid) is not { } slept || slept < atLeast)
                return false;

            underWay |= _stasis.IsFarAsleep(ship.Grid);
        }

        return underWay;
    }

    /// <summary>
    /// Whether an encounter with a clock on it has slept past the limit, with no player on its warrant and nobody who
    /// runs it wanting it kept.
    /// </summary>
    private bool LeftAlone(EntityUid uid, WGEncounterComponent encounter)
    {
        if (_sleepLimit <= TimeSpan.Zero || encounter.Expires == null || !AreShipsAsleep(encounter, _sleepLimit)
            || WarrantContested(uid, encounter))
            return false;

        var ev = new WGEncounterLeftAloneEvent(uid);
        RaiseLocalEvent(uid, ref ev, true);
        return !ev.Stays;
    }
}
