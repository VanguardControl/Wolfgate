using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipAdmin;
using Content.Server.Chat.Managers;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared._Goobstation.ItemMiner;
using Content.Shared.Mobs.Systems;
using Content.Shared.Research.Components;
using Prometheus;
using Robust.Shared.Enums;

namespace Content.Server._WG.ColdStorage;

/// <summary>
/// Ships somebody owns. One goes into stasis, its power on or off, once nobody has been aboard or near it for a while,
/// and its owners are told. One with an NPC crew, or a machine aboard that earns by itself, stays awake.
/// </summary>
public sealed partial class WGGridStasisSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private WGShipAdminSystem _ships = default!;

    /// <summary>How long after its owners were told that a ship sleeps they may be told again.</summary>
    private static readonly TimeSpan TellAgain = TimeSpan.FromHours(1);

    private static readonly Gauge PlayerShipsGauge = Metrics.CreateGauge(
        "wg_stasis_player_ships",
        "Ships somebody owns: in use, with nobody near, with nobody near but a crew or machine at work aboard, or in stasis",
        new GaugeConfiguration { LabelNames = ["state"] });

    private static readonly Gauge PlayerShipEntitiesGauge = Metrics.CreateGauge(
        "wg_stasis_player_ship_entities",
        "Entities grid stasis has paused on ships somebody owns");

    /// <summary>Ships docked at a station, straight to it or by way of other ships.</summary>
    private readonly HashSet<EntityUid> _berths = new();

    /// <summary>When each ship's owners were last told that it sleeps.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _told = new();

    private readonly HashSet<Entity<WGCrewComponent>> _crews = new();
    private readonly HashSet<Entity<ResearchServerComponent>> _servers = new();
    private readonly HashSet<Entity<ItemMinerComponent>> _miners = new();

    private float _playerRange;
    private float _berthedRange;
    private float _playerIdle;

    private void InitializePlayerShips()
    {
        Subs.CVar(_cfg, WGStasisCVars.PlayerRange, value => _playerRange = value, true);
        Subs.CVar(_cfg, WGStasisCVars.BerthedRange, value => _berthedRange = value, true);
        Subs.CVar(_cfg, WGStasisCVars.PlayerIdle, value => _playerIdle = value, true);
    }

    /// <summary>Seconds nobody has to have been near an owned ship before it sleeps, fewer while the server is busy.</summary>
    private float PlayerIdle => _playerIdle * _worldBudget.ShipShare;

    /// <summary>Metres within which someone keeps an owned ship awake or wakes it.</summary>
    private float PlayerRangeOf(EntityUid grid)
    {
        return _berths.Contains(grid) ? MathF.Min(_berthedRange, _playerRange) : _playerRange;
    }

    /// <summary>Lists the ships docked at a station, with those docked to them in turn.</summary>
    private void MarkBerths()
    {
        _berths.Clear();
        _group.Clear();
        foreach (var (ship, _) in _berthed)
        {
            if (_berths.Add(ship))
                _group.Add(ship);
        }

        for (var i = 0; i < _group.Count; i++)
        {
            if (!_docks.TryGetValue(_group[i], out var links))
                continue;

            foreach (var ship in links)
            {
                if (_berths.Add(ship))
                    _group.Add(ship);
            }
        }
    }

    /// <summary>
    /// Wakes an owned ship or, once nobody has been near it for long enough, pauses it. Only someone aboard has it woken
    /// ahead of the budget: its doors and docks, which answer someone outside, are never paused.
    /// </summary>
    private void EvaluatePlayerShip(WGStasisGrid rec, TransformComponent xform, bool busy)
    {
        var now = _timing.CurTime;
        var near = busy || rec.Distance <= PlayerRangeOf(rec.Grid);
        var urgent = busy || rec.Distance <= 0f;
        switch (rec.State)
        {
            case WGGridStasisState.Awake when near:
                rec.IdleSince = null;
                rec.AtWork = false;
                break;
            case WGGridStasisState.Awake:
                rec.IdleSince ??= now;
                var alone = now - rec.IdleSince.Value;
                if (alone.TotalSeconds < PlayerIdle)
                    break;

                // The policy is from the last registry refresh; it may have landed or been given up since.
                rec.Policy = PolicyOf(rec.Grid, xform);
                rec.AtWork = rec.Policy == WGStasisPolicy.PlayerShip && IsAtWork(rec.Grid);
                if (rec.Policy != WGStasisPolicy.PlayerShip || rec.AtWork)
                {
                    rec.IdleSince = now;
                    break;
                }

                BeginPausing(rec);
                TellOwners(rec.Grid, alone);
                break;
            case WGGridStasisState.Pausing when near:
            case WGGridStasisState.Paused when near:
                var reason = !busy ? "viewer"
                    : _pins.ContainsKey(rec.Grid) ? "pin"
                    : _holds.ContainsKey(rec.Grid) ? "hold"
                    : _ftlQuery.HasComp(rec.Grid) ? "ftl"
                    : "policy";
                BeginWaking(rec, urgent, reason);
                break;
            case WGGridStasisState.Waking:
                rec.Urgent |= urgent;
                break;
        }
    }

    /// <summary>Whether something aboard has to go on with nobody there: a living NPC crew, research, or a machine that turns out goods by itself.</summary>
    private bool IsAtWork(EntityUid grid)
    {
        _crews.Clear();
        _lookup.GetGridEntities(grid, _crews);
        if (_crews.Any(crew => !_mobState.IsDead(crew)))
            return true;

        _servers.Clear();
        _lookup.GetGridEntities(grid, _servers);
        if (_servers.Any(server => _research.GetPointsPerSecond(server, server) > 0))
            return true;

        _miners.Clear();
        _lookup.GetGridEntities(grid, _miners);
        return _miners.Any(IsMining);
    }

    private bool IsMining(Entity<ItemMinerComponent> miner)
    {
        var check = new ItemMinerCheckEvent(miner.Comp.Proto);
        RaiseLocalEvent(miner.Owner, ref check);
        return !check.Cancelled
               && (!miner.Comp.NeedApcPower || _power.IsPowered(miner.Owner))
               && (!miner.Comp.NeedsAnchored || Transform(miner).Anchored);
    }

    /// <summary>Tells a ship's owners who are connected that it has gone to sleep, and how long it was alone.</summary>
    private void TellOwners(EntityUid grid, TimeSpan alone)
    {
        var now = _timing.CurTime;
        if (_told.TryGetValue(grid, out var last) && now - last < TellAgain)
            return;

        foreach (var gone in _told.Keys.Where(ship => TerminatingOrDeleted(ship)).ToList())
        {
            _told.Remove(gone);
        }

        _told[grid] = now;
        var message = Loc.GetString("wg-player-ship-asleep", ("ship", Name(grid)), ("minutes", Math.Max(1, Math.Round(alone.TotalMinutes))));
        foreach (var user in _ships.OwnerAccounts(grid))
        {
            if (_players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame)
                _chat.DispatchServerMessage(session, message);
        }
    }

    private void SamplePlayerShips()
    {
        var (used, alone, working, asleep, paused) = (0, 0, 0, 0, 0);
        foreach (var rec in _grids.Values)
        {
            if (rec.Policy != WGStasisPolicy.PlayerShip)
                continue;

            paused += rec.Paused.Count;
            if (rec.State != WGGridStasisState.Awake)
                asleep++;
            else if (rec.IdleSince == null)
                used++;
            else if (rec.AtWork)
                working++;
            else
                alone++;
        }

        PlayerShipsGauge.WithLabels("in_use").Set(used);
        PlayerShipsGauge.WithLabels("alone").Set(alone);
        PlayerShipsGauge.WithLabels("at_work").Set(working);
        PlayerShipsGauge.WithLabels("asleep").Set(asleep);
        PlayerShipEntitiesGauge.Set(paused);
    }
}
