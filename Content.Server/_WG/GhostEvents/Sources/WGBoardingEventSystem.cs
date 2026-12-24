using Content.Server._WG.BoardingAction.Components;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew;
using Content.Shared._WG.GhostEvents;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server._WG.GhostEvents.Sources;

/// <summary>
/// Ships being boarded: players an NPC crew has turned on aboard its ship, an NPC raiding party aboard its prey, and a
/// hacking cable holding a ship. One row for each ship boarded.
/// </summary>
public sealed partial class WGBoardingEventSystem : EntitySystem
{
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>The players each ship's crew has raised the alarm over, while they are aboard.</summary>
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _boarders = new();
    private readonly List<EntityUid> _over = new();
    private readonly HashSet<EntityUid> _reported = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGCrewAlertClearedEvent>(OnCleared);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _boarders.Clear());
    }

    /// <summary>Whether a ship was listed as boarded at the last look.</summary>
    public bool IsBoarded(EntityUid ship)
    {
        return _reported.Contains(ship);
    }

    private void OnAlert(ref WGCrewAlertEvent args)
    {
        if (!_events.Enabled)
            return;

        foreach (var hostile in args.Hostiles)
        {
            // The hostiles of an alert can be ships as well.
            if (!HasComp<ActorComponent>(hostile) || Transform(hostile).GridUid != args.Grid || _people.IsStation(args.Grid))
                continue;

            if (!_boarders.TryGetValue(args.Grid, out var aboard))
                _boarders[args.Grid] = aboard = new HashSet<EntityUid>();

            aboard.Add(hostile);
        }
    }

    private void OnCleared(ref WGCrewAlertClearedEvent args)
    {
        _boarders.Remove(args.Grid);
    }

    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        _reported.Clear();
        _over.Clear();
        foreach (var (ship, aboard) in _boarders)
        {
            aboard.RemoveWhere(boarder => !_people.TryGetPerson(boarder, out var person) || person.Grid != ship);
            if (aboard.Count == 0 || TerminatingOrDeleted(ship))
            {
                _over.Add(ship);
                continue;
            }

            Report(ship, Loc.GetString("wg-live-event-boarding-detail-players", ("ship", _people.GridName(ship)), ("count", aboard.Count)), args.Lasts);
        }

        foreach (var ship in _over)
        {
            _boarders.Remove(ship);
        }

        var encounters = EntityQueryEnumerator<WGEncounterComponent>();
        while (encounters.MoveNext(out var encounter))
        {
            foreach (var raider in encounter.Ships.Values)
            {
                if (raider.RaidEnds == null || raider.Boarded is not { } prey || TerminatingOrDeleted(prey) || TerminatingOrDeleted(raider.Grid))
                    continue;

                Report(prey, Loc.GetString("wg-live-event-boarding-detail-raid", ("ship", _people.GridName(prey)), ("other", _people.GridName(raider.Grid))), args.Lasts);
            }
        }

        var hacked = EntityQueryEnumerator<WGHackedGridComponent>();
        while (hacked.MoveNext(out var ship, out var hack))
        {
            foreach (var hacker in hack.Hackers.Values)
            {
                if (TerminatingOrDeleted(hacker))
                    continue;

                Report(ship, Loc.GetString("wg-live-event-boarding-detail-hack", ("ship", _people.GridName(ship)), ("other", _people.GridName(hacker))), args.Lasts);
                break;
            }
        }
    }

    private void Report(EntityUid ship, string detail, TimeSpan lasts)
    {
        if (_reported.Add(ship))
            _people.Report(ship, $"boarding:{ship}", ship, "wg-live-event-boarding", detail, WGLiveEventUrgency.Urgent, lasts);
    }
}
