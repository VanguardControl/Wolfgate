using Content.Server._WG.RoundSetup;
using Content.Shared._WG.QuickSignals;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Ghost;
using Robust.Shared.Player;

namespace Content.Server._WG.QuickSignals;

/// <summary>Keeps signals bearable in a crowd: each reaches the nearest few strangers, and the sender's whole crew.</summary>
public sealed partial class WGQuickSignalSystem
{
    [Dependency] private WGRoundSetupSystem _roundSetup = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;

    /// <summary>
    /// Which of those who would hear a signal are sent it, and whether each is the sender's crew: the nearest few
    /// strangers, every crewmate and every ghost.
    /// </summary>
    public List<(EntityUid Body, bool Crew)> Reached(EntityUid sender, WGQuickSignalPrototype signal, List<EntityUid> heard)
    {
        var reach = _cfg.GetCVar(signal.Urgent ? WGQuickSignalCVars.UrgentReach : WGQuickSignalCVars.Reach);
        var from = _transform.GetWorldPosition(sender);

        var byDistance = new List<(EntityUid Body, float Distance)>(heard.Count);
        foreach (var body in heard)
        {
            byDistance.Add((body, (_transform.GetWorldPosition(body) - from).LengthSquared()));
        }

        byDistance.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        var crew = CrewOf(sender, heard);
        var reached = new List<(EntityUid, bool)>();
        var strangers = 0;
        foreach (var (body, _) in byDistance)
        {
            var mate = crew.Contains(body);
            if (!mate && !HasComp<GhostComponent>(body) && reach > 0 && ++strangers > reach)
                continue;

            reached.Add((body, mate));
        }

        return reached;
    }

    /// <summary>Which of these bodies are in the sender's Crew Setup crew, or are crew of a ship the sender is crew of.</summary>
    private HashSet<EntityUid> CrewOf(EntityUid sender, List<EntityUid> bodies)
    {
        var crew = new HashSet<EntityUid>();
        if (TryComp<ActorComponent>(sender, out var actor))
        {
            foreach (var (_, body) in _roundSetup.CrewInRound(actor.PlayerSession.UserId))
            {
                crew.Add(body);
            }
        }

        var ships = EntityQueryEnumerator<WGShipAccessComponent>();
        while (ships.MoveNext(out var grid, out var ship))
        {
            if (!IsShipCrew(sender, (grid, ship)))
                continue;

            foreach (var body in bodies)
            {
                if (!crew.Contains(body) && IsShipCrew(body, (grid, ship)))
                    crew.Add(body);
            }
        }

        return crew;
    }

    /// <summary>The ship's owner, its linked crew and the cards on its allow list. A linked company or faction is too wide.</summary>
    private bool IsShipCrew(EntityUid body, Entity<WGShipAccessComponent> ship)
    {
        if (_shipAccess.IsOwner(body, ship))
            return true;

        return _shipAccess.TryGetCard(body, out var card) && _shipAccess.TryGetKey(card, out var key) &&
               (ship.Comp.CrewKeys.Contains(key) || _shipAccess.TryGetEntry(ship.Comp, key, out _));
    }
}
