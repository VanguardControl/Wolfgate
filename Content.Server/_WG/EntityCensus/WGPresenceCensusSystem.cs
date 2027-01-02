using System.Linq;
using System.Numerics;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Afk;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Components;
using Prometheus;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.EntityCensus;

/// <summary>
/// Counts who is on the server and what runs without them: people by what they are doing, thinking NPCs and AI ships
/// by how near a living player is, player ships nobody uses, and the dead NPCs lying about. Only reports: nothing is
/// put to sleep or deleted. The answer goes to gauges, a few log lines and <c>wg_presence</c>.
/// </summary>
public sealed partial class WGPresenceCensusSystem : EntitySystem
{
    /// <summary>Upper edge in metres of every <see cref="WGNearness"/> that has one.</summary>
    private static readonly float[] Edges = { 500f, 1000f, 2000f, 3000f, 4500f };

    private static readonly Gauge PeopleGauge = Metrics.CreateGauge(
        "wg_people",
        "Sessions by what they are doing and whether they have done nothing for a while",
        new GaugeConfiguration { LabelNames = ["state", "idle"] });

    private static readonly Gauge NpcGauge = Metrics.CreateGauge(
        "wg_npcs_awake",
        "Thinking NPCs by kind and by how near a living player is, in metres",
        new GaugeConfiguration { LabelNames = ["kind", "nearest"] });

    private static readonly Gauge NpcPausedGauge = Metrics.CreateGauge(
        "wg_npcs_paused",
        "NPCs marked awake on a paused grid, by kind",
        new GaugeConfiguration { LabelNames = ["kind"] });

    private static readonly Gauge ShipGauge = Metrics.CreateGauge(
        "wg_ai_ships",
        "AI ships by what flies them and by how near a living player is, in metres",
        new GaugeConfiguration { LabelNames = ["kind", "nearest"] });

    private static readonly Gauge SimulatedGauge = Metrics.CreateGauge(
        "wg_ai_ships_simulated",
        "Encounter ships that are a simulated stand-in");

    private static readonly Gauge KeptGauge = Metrics.CreateGauge(
        "wg_ai_ships_kept",
        "Spawned encounter ships by what keeps them from going back to simulation",
        new GaugeConfiguration { LabelNames = ["reason"] });

    private static readonly Gauge UnusedGauge = Metrics.CreateGauge(
        "wg_player_ships_unused",
        "Player ships nobody has been aboard or near for this many minutes",
        new GaugeConfiguration { LabelNames = ["docked", "minutes"] });

    private static readonly Gauge UnusedEntityGauge = Metrics.CreateGauge(
        "wg_player_ships_unused_entities",
        "Entities on player ships nobody has been aboard or near for this many minutes",
        new GaugeConfiguration { LabelNames = ["docked", "minutes"] });

    private static readonly Gauge BodyGauge = Metrics.CreateGauge(
        "wg_npc_bodies",
        "Dead mobs without a mind, by where they lie",
        new GaugeConfiguration { LabelNames = ["place"] });

    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _sessions = default!;
    [Dependency] private JoinQueueManager _queue = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private LobbyIdleSystem _lobby = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private WGEncounterSystem _encounters = default!;
    [Dependency] private WGEntityCensusSystem _census = default!;
    [Dependency] private WGPlayerShipSystem _playerShips = default!;

    /// <summary>Where the living players are on each map, refilled at every count.</summary>
    private readonly Dictionary<MapId, List<Vector2>> _players = new();

    /// <summary>When someone last pressed something in a window, which the game's own idle clock doesn't see.</summary>
    private readonly Dictionary<ICommonSession, TimeSpan> _pressed = new();

    /// <summary>When each player ship was last in use.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _used = new();

    private readonly HashSet<EntityUid> _aboard = new();
    private readonly HashSet<EntityUid> _berthed = new();
    private readonly HashSet<EntityUid> _encounterGrids = new();
    private readonly HashSet<EntityUid> _coreGrids = new();
    private readonly HashSet<string> _reasons = new();
    private readonly Stopwatch _watch = new();

    private float _interval;
    private int _logEvery;
    private TimeSpan _idleAfter;
    private float _shipRange;
    private float _berthRange;
    private TimeSpan _next;
    private int _counted;

    /// <summary>The last count, or null before the first.</summary>
    public WGPresenceCensus? Last { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, WGPresenceCensusCVars.Interval, value => _interval = value, true);
        Subs.CVar(_cfg, WGPresenceCensusCVars.LogEvery, value => _logEvery = value, true);
        Subs.CVar(_cfg, WGPresenceCensusCVars.IdleMinutes, value => _idleAfter = TimeSpan.FromMinutes(value), true);
        Subs.CVar(_cfg, WGPresenceCensusCVars.ShipRange, value => _shipRange = value, true);
        Subs.CVar(_cfg, WGPresenceCensusCVars.BerthRange, value => _berthRange = value, true);
        SubscribeLocalEvent<BoundUserInterfaceMessageReceivedEvent>(OnPressed);
        SubscribeLocalEvent<GridRemovalEvent>(ev => _used.Remove(ev.EntityUid));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _sessions.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _sessions.PlayerStatusChanged -= OnStatusChanged;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _used.Clear();
        _players.Clear();
    }

    private void OnPressed(ref BoundUserInterfaceMessageReceivedEvent ev)
    {
        if (TryComp<ActorComponent>(ev.Actor, out var actor))
            _pressed[actor.PlayerSession] = _timing.RealTime;
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _pressed.Remove(args.Session);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_interval <= 0f || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(_interval);
        var census = TakeNow();

        _counted++;
        if (_logEvery <= 0 || _counted % _logEvery != 0)
            return;

        foreach (var line in Describe(census))
        {
            Log.Info(line);
        }
    }

    /// <summary>How long since someone last pressed a key, gave a command or used a window; null if they aren't connected.</summary>
    public TimeSpan? IdleFor(ICommonSession session)
    {
        // The lobby has its own clock, which any use of the mouse or keyboard resets. Admins aren't on it.
        if (StateOf(session) == WGPersonState.Lobby && _lobby.IdleFor(session) is { } waiting)
            return waiting;

        if (_afk.WGIdleTime(session) is not { } idle)
            return null;

        if (!_pressed.TryGetValue(session, out var pressed))
            return idle;

        var since = _timing.RealTime - pressed;
        return since < idle ? since : idle;
    }

    /// <summary>What someone is doing.</summary>
    public WGPersonState StateOf(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame)
            return _queue.IsWaiting(session.UserId) ? WGPersonState.Queued : WGPersonState.Connecting;

        if (session.AttachedEntity is { } body)
            return HasComp<GhostComponent>(body) ? WGPersonState.Ghost : WGPersonState.Playing;

        return _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) && status == PlayerGameStatus.JoinedGame
            ? WGPersonState.Ghost
            : WGPersonState.Lobby;
    }

    /// <summary>Counts everything now, in one tick, and publishes it.</summary>
    public WGPresenceCensus TakeNow()
    {
        _watch.Restart();
        var census = new WGPresenceCensus { Taken = _timing.CurTime };
        CountPeople(census);
        CountNpcs(census);
        CountShips(census);
        CountPlayerShips(census);
        CountBodies(census);
        census.TookMs = _watch.Elapsed.TotalMilliseconds;

        Publish(census);
        Last = census;
        return census;
    }

    private void CountPeople(WGPresenceCensus census)
    {
        foreach (var list in _players.Values)
        {
            list.Clear();
        }

        _aboard.Clear();
        foreach (var session in _sessions.Sessions)
        {
            if (session.Status is SessionStatus.Disconnected or SessionStatus.Zombie)
                continue;

            var state = StateOf(session);
            census.People[(int) state]++;
            if (IdleFor(session) is { } idle && idle >= _idleAfter)
                census.Idle[(int) state]++;

            if (state == WGPersonState.Playing && session.AttachedEntity is { } body)
                NotePlayer(body);
        }

        // Someone who disconnected, or sleeps in a body they can come back to, is still aboard.
        var minds = AllEntityQuery<MindComponent>();
        while (minds.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is { } owned
                && !TerminatingOrDeleted(owned)
                && !HasComp<GhostComponent>(owned)
                && Transform(Outside(owned)).GridUid is { } grid)
                _aboard.Add(grid);
        }
    }

    /// <summary>Notes where a living player is.</summary>
    private void NotePlayer(EntityUid body)
    {
        if (CompOrNull<MobStateComponent>(body)?.CurrentState == MobState.Dead)
            return;

        var xform = Transform(Outside(body));
        if (xform.MapID == MapId.Nullspace)
            return;

        if (xform.GridUid is { } grid)
            _aboard.Add(grid);

        if (!_players.TryGetValue(xform.MapID, out var list))
            _players[xform.MapID] = list = new List<Vector2>();

        list.Add(_transform.GetWorldPosition(xform));
    }

    /// <summary>The vehicle someone rides in the cabin of, which is on a map of its own, or else themselves.</summary>
    private EntityUid Outside(EntityUid uid)
    {
        return TryComp<VehicleInteriorOccupantComponent>(uid, out var occupant) && Exists(occupant.Vehicle)
            ? occupant.Vehicle
            : uid;
    }

    /// <summary>How near the nearest living player is to an entity.</summary>
    private WGNearness NearnessOf(EntityUid uid)
    {
        var xform = Transform(Outside(uid));
        if (!_players.TryGetValue(xform.MapID, out var players) || players.Count == 0)
            return WGNearness.Nobody;

        var at = _transform.GetWorldPosition(xform);
        var nearest = float.MaxValue;
        foreach (var player in players)
        {
            nearest = MathF.Min(nearest, (player - at).LengthSquared());
        }

        for (var i = 0; i < Edges.Length; i++)
        {
            if (nearest < Edges[i] * Edges[i])
                return (WGNearness) i;
        }

        return WGNearness.Beyond;
    }

    private void CountNpcs(WGPresenceCensus census)
    {
        _coreGrids.Clear();
        var query = AllEntityQuery<ActiveNPCComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            var kind = KindOf(uid, xform);
            if (Paused(uid))
            {
                census.NpcsPaused[(int) kind]++;
                continue;
            }

            census.Npcs[(int) kind, (int) NearnessOf(uid)]++;
            if (kind == WGNpcKind.ShipCore && xform.GridUid is { } grid)
                _coreGrids.Add(grid);
        }
    }

    private WGNpcKind KindOf(EntityUid uid, TransformComponent xform)
    {
        if (TryComp<WGCrewComponent>(uid, out var crew))
        {
            return HasComp<WGEncounterGridComponent>(crew.HomeShip ?? xform.GridUid)
                ? WGNpcKind.EncounterCrew
                : WGNpcKind.OtherCrew;
        }

        if (HasComp<TraderComponent>(uid))
            return WGNpcKind.Trader;

        if (!HasComp<MobStateComponent>(uid))
        {
            if (HasComp<ShuttleConsoleComponent>(uid))
                return WGNpcKind.Console;

            return HasComp<GunComponent>(uid) ? WGNpcKind.Turret : WGNpcKind.ShipCore;
        }

        return xform.MapUid is { } map && _dormancy.PlanetOf(map) != null ? WGNpcKind.Wildlife : WGNpcKind.Other;
    }

    private void CountShips(WGPresenceCensus census)
    {
        _encounterGrids.Clear();
        var query = AllEntityQuery<WGEncounterComponent>();
        while (query.MoveNext(out _, out var encounter))
        {
            foreach (var ship in encounter.Ships.Values)
            {
                if (TerminatingOrDeleted(ship.Grid))
                    continue;

                if (ship.Virtual)
                {
                    census.Simulated++;
                    continue;
                }

                _encounterGrids.Add(ship.Grid);
                census.Ships[(int) WGAiShipKind.Encounter, (int) NearnessOf(ship.Grid)]++;
                var reason = _encounters.KeptReal(encounter, ship).ToString();
                census.Kept[reason] = census.Kept.GetValueOrDefault(reason) + 1;
            }
        }

        foreach (var grid in _coreGrids)
        {
            if (!_encounterGrids.Contains(grid))
                census.Ships[(int) WGAiShipKind.Core, (int) NearnessOf(grid)]++;
        }
    }

    private void CountPlayerShips(WGPresenceCensus census)
    {
        FindBerthed();
        var counts = _census.Last?.GridCounts;
        var now = _timing.CurTime;
        var query = AllEntityQuery<ShuttleDeedComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var grid, out var xform))
        {
            census.PlayerShips++;
            var docked = _berthed.Contains(uid);
            if (!_used.TryGetValue(uid, out var used)
                || _aboard.Contains(uid)
                || PlayerWithin(uid, grid, xform, docked ? _berthRange : _shipRange))
                _used[uid] = used = now;

            for (var i = 0; i < WGPresenceCensus.Minutes.Length; i++)
            {
                if ((now - used).TotalMinutes < WGPresenceCensus.Minutes[i])
                    continue;

                var row = census.Unused[i, docked ? 1 : 0];
                census.Unused[i, docked ? 1 : 0] = new WGUnusedShips(row.Hulls + 1, row.Entities + (counts?.GetValueOrDefault(uid) ?? 0));
            }
        }
    }

    /// <summary>Finds every grid docked at a station.</summary>
    private void FindBerthed()
    {
        _berthed.Clear();
        var docks = AllEntityQuery<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out var dock, out var xform))
        {
            if (dock.DockedWith is { } other
                && xform.GridUid is { } ship
                && Transform(other).GridUid is { } alongside
                && alongside != ship
                && _playerShips.IsStation(alongside))
                _berthed.Add(ship);
        }
    }

    /// <summary>Sets when a player ship was last in use, for tests.</summary>
    internal void SetUsed(EntityUid ship, TimeSpan time)
    {
        _used[ship] = time;
    }

    /// <summary>Whether a living player is within this range of a hull's bounds.</summary>
    private bool PlayerWithin(EntityUid uid, MapGridComponent grid, TransformComponent xform, float range)
    {
        if (!_players.TryGetValue(xform.MapID, out var players))
            return false;

        var bounds = _transform.GetWorldMatrix(xform).TransformBox(grid.LocalAABB);
        foreach (var player in players)
        {
            if ((bounds.ClosestPoint(player) - player).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }

    private void CountBodies(WGPresenceCensus census)
    {
        var query = AllEntityQuery<MobStateComponent, MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var meta, out var xform))
        {
            if (mob.CurrentState != MobState.Dead || CompOrNull<MindContainerComponent>(uid)?.HasMind == true)
                continue;

            if ((meta.Flags & MetaDataFlags.InContainer) != 0)
                census.BodiesStored++;
            else
                census.Bodies[(int) _census.KindOf(xform)]++;
        }
    }

    private void Publish(WGPresenceCensus census)
    {
        for (var i = 0; i < (int) WGPersonState.Count; i++)
        {
            var state = ((WGPersonState) i).ToString();
            PeopleGauge.WithLabels(state, "yes").Set(census.Idle[i]);
            PeopleGauge.WithLabels(state, "no").Set(census.People[i] - census.Idle[i]);
        }

        for (var near = 0; near < (int) WGNearness.Count; near++)
        {
            var name = ((WGNearness) near).ToString();
            for (var kind = 0; kind < (int) WGNpcKind.Count; kind++)
            {
                NpcGauge.WithLabels(((WGNpcKind) kind).ToString(), name).Set(census.Npcs[kind, near]);
            }

            for (var kind = 0; kind < (int) WGAiShipKind.Count; kind++)
            {
                ShipGauge.WithLabels(((WGAiShipKind) kind).ToString(), name).Set(census.Ships[kind, near]);
            }
        }

        for (var kind = 0; kind < (int) WGNpcKind.Count; kind++)
        {
            NpcPausedGauge.WithLabels(((WGNpcKind) kind).ToString()).Set(census.NpcsPaused[kind]);
        }

        SimulatedGauge.Set(census.Simulated);
        _reasons.UnionWith(census.Kept.Keys);
        foreach (var reason in _reasons)
        {
            KeptGauge.WithLabels(reason).Set(census.Kept.GetValueOrDefault(reason));
        }

        for (var i = 0; i < WGPresenceCensus.Minutes.Length; i++)
        {
            var minutes = WGPresenceCensus.Minutes[i].ToString();
            for (var docked = 0; docked < 2; docked++)
            {
                var where = docked == 1 ? "yes" : "no";
                UnusedGauge.WithLabels(where, minutes).Set(census.Unused[i, docked].Hulls);
                UnusedEntityGauge.WithLabels(where, minutes).Set(census.Unused[i, docked].Entities);
            }
        }

        for (var i = 0; i < (int) WGCensusKind.Count; i++)
        {
            BodyGauge.WithLabels(((WGCensusKind) i).ToString()).Set(census.Bodies[i]);
        }

        BodyGauge.WithLabels("Stored").Set(census.BodiesStored);
    }

    /// <summary>The count in a few lines, for the log and the console.</summary>
    public static IEnumerable<string> Describe(WGPresenceCensus census)
    {
        var people = Enumerable.Range(0, (int) WGPersonState.Count)
            .Select(i => $"{(WGPersonState) i} {census.People[i]} ({census.Idle[i]} idle)");
        yield return $"Presence census, people: {string.Join(", ", people)}. Took {census.TookMs:F2} ms.";

        var bands = string.Join("/", Enumerable.Range(0, (int) WGNearness.Count).Select(i => (WGNearness) i));
        var npcs = Enumerable.Range(0, (int) WGNpcKind.Count)
            .Select(i => $"{(WGNpcKind) i} {Row(census.Npcs, i)} ({census.NpcsPaused[i]} paused)");
        yield return $"Presence census, thinking NPCs by nearest player ({bands}): {string.Join(", ", npcs)}.";

        var ships = Enumerable.Range(0, (int) WGAiShipKind.Count).Select(i => $"{(WGAiShipKind) i} {Row(census.Ships, i)}");
        var kept = census.Kept.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}");
        yield return $"Presence census, AI ships by nearest player ({bands}): {string.Join(", ", ships)}, {census.Simulated} simulated. "
                     + $"What keeps encounter ships real: {string.Join(", ", kept)}.";

        var unused = Enumerable.Range(0, WGPresenceCensus.Minutes.Length)
            .Select(i => $"{WGPresenceCensus.Minutes[i]} min: {census.Unused[i, 0].Hulls} out ({census.Unused[i, 0].Entities} entities), "
                         + $"{census.Unused[i, 1].Hulls} docked ({census.Unused[i, 1].Entities} entities)");
        yield return $"Presence census, {census.PlayerShips} player ships, unused for {string.Join("; ", unused)}.";

        var bodies = Enumerable.Range(0, (int) WGCensusKind.Count)
            .Where(i => census.Bodies[i] > 0)
            .Select(i => $"{(WGCensusKind) i} {census.Bodies[i]}");
        yield return $"Presence census, NPC bodies: {string.Join(", ", bodies.Append($"Stored {census.BodiesStored}"))}.";
    }

    /// <summary>One kind's figures from the nearest band to the farthest.</summary>
    private static string Row(int[,] table, int kind)
    {
        return string.Join("/", Enumerable.Range(0, table.GetLength(1)).Select(i => table[kind, i]));
    }
}
