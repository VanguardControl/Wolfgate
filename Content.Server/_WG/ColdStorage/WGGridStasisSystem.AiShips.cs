using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.DroneControl;
using Prometheus;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.ColdStorage;

/// <summary>
/// Ships an NPC steers or fires the guns of. One stays awake while someone is in far range, while it is on its way to
/// people, or while whoever runs it has it fly on. Left alone it goes into stasis with its hull stopped, and wakes once
/// someone is in far wake range.
/// </summary>
public sealed partial class WGGridStasisSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    /// <summary>A stopped hull moving no faster than this, in m/s and rad/s, hasn't been moved by anything else.</summary>
    private const float Still = 0.1f;

    private static readonly Gauge HelmedGauge = Metrics.CreateGauge(
        "wg_stasis_npc_helmed",
        "Ships an NPC flies, by whether someone is near, they fly on with nobody near, are left alone or are in stasis",
        new GaugeConfiguration { LabelNames = ["state"] });

    /// <summary>The ships NPCs fly at this look, and those in stasis that had one at the helm.</summary>
    private readonly List<WGStasisGrid> _helmed = new();

    /// <summary>What each of them steers for or fires at.</summary>
    private readonly List<(WGStasisGrid Ship, EntityUid Goal)> _goals = new();

    private readonly HashSet<EntityUid> _noted = new();

    /// <summary>Ships flown with no regard to who is near: a player's autopilot or drone, an owned ship, or an NPC that flies on.</summary>
    private readonly HashSet<EntityUid> _flown = new();

    /// <summary>Ships NPCs fly with someone in range or on their way to people.</summary>
    private readonly HashSet<EntityUid> _company = new();

    /// <summary>Ships NPCs fly that nobody is near, awake or in stasis, as of the last look.</summary>
    private readonly HashSet<EntityUid> _far = new();

    /// <summary>Ships in stasis, or coming out of it, that someone has come near or that have to fly on.</summary>
    private readonly HashSet<EntityUid> _approached = new();

    private (int Near, int FlyingOn, int Alone, int Asleep) _helmCounts;

    private bool _farShips;
    private float _farRange;
    private float _farWakeRange;
    private float _farIdle;

    private EntityQuery<ShuttleConsoleComponent> _consoleQuery;
    private EntityQuery<DroneControlComponent> _droneQuery;
    private EntityQuery<PhysicsComponent> _bodyQuery;

    private void InitializeFar()
    {
        _consoleQuery = GetEntityQuery<ShuttleConsoleComponent>();
        _droneQuery = GetEntityQuery<DroneControlComponent>();
        _bodyQuery = GetEntityQuery<PhysicsComponent>();

        Subs.CVar(_cfg, WGStasisCVars.FarShips, value => _farShips = value, true);
        Subs.CVar(_cfg, WGStasisCVars.FarRange, value => _farRange = value, true);
        Subs.CVar(_cfg, WGStasisCVars.FarWakeRange, value => _farWakeRange = value, true);
        Subs.CVar(_cfg, WGStasisCVars.FarIdle, value => _farIdle = value, true);
    }

    /// <summary>How long a grid has been in stasis or going into it; null for one that isn't.</summary>
    public TimeSpan? SleepTime(EntityUid grid)
    {
        return IsInStasis(grid) ? _timing.CurTime - _grids[grid].PausedSince : null;
    }

    /// <summary>Whether a grid went into stasis with an NPC at the helm and is in it still.</summary>
    public bool IsFarAsleep(EntityUid grid) => IsInStasis(grid) && _grids[grid].Far;

    /// <summary>
    /// Whether someone is aboard or near a ship, or it is on its way to people. For handlers of
    /// <see cref="WGFarShipEvent"/>, to keep ships that fly together awake together.
    /// </summary>
    public bool HasCompany(EntityUid grid)
    {
        return _company.Contains(grid) || _distances.TryGetValue(grid, out var distance) && distance <= StashRange;
    }

    /// <summary>Whether what one ship does to another wakes nobody: NPCs fly both, and nobody is near either.</summary>
    private bool IsUnseen(EntityUid grid, EntityUid other) => _far.Contains(grid) && _far.Contains(other);

    /// <summary>Seconds a grid must go unattended before it is put in stasis.</summary>
    private float IdleOf(EntityUid grid) => _far.Contains(grid) ? MathF.Min(_farIdle, _idle) : _idle;

    private void ClearFar()
    {
        _helmed.Clear();
        _goals.Clear();
        _noted.Clear();
        _flown.Clear();
        _company.Clear();
        _far.Clear();
        _approached.Clear();
        _helmCounts = default;
    }

    /// <summary>Lists the ships something flies or fires the guns of, before the viewers near them are looked for.</summary>
    private void GatherHelmed()
    {
        ClearFar();

        var steerers = EntityQueryEnumerator<ShipSteererComponent, TransformComponent>();
        while (steerers.MoveNext(out var uid, out var steerer, out var xform))
        {
            if (xform.GridUid is { } grid)
                NoteHelm(grid, steerer.Coordinates.EntityId, FliesForPlayer(uid));
        }

        var gunners = EntityQueryEnumerator<ShipTargetingComponent, TransformComponent>();
        while (gunners.MoveNext(out var uid, out var gunner, out var xform))
        {
            if (xform.GridUid is { } grid)
                NoteHelm(grid, gunner.Target.EntityId, FliesForPlayer(uid));
        }

        // In stasis the crew is paused, so the queries above pass it over.
        foreach (var rec in _grids.Values)
        {
            if (!rec.Far)
                continue;

            NoteShip(rec);
            foreach (var goal in rec.Goals)
            {
                _goals.Add((rec, goal));
            }
        }
    }

    /// <summary>Keeps what a ship going into stasis is after, so that it still wakes once people are aboard it.</summary>
    private void KeepGoals(WGStasisGrid rec)
    {
        rec.Goals.Clear();
        if (!rec.Far)
            return;

        foreach (var (ship, goal) in _goals)
        {
            if (ship == rec && !rec.Goals.Contains(goal))
                rec.Goals.Add(goal);
        }
    }

    /// <summary>Whether what steers a ship does so for a player: a shuttle console's autopilot, or a drone under a control console.</summary>
    private bool FliesForPlayer(EntityUid helm) => _consoleQuery.HasComp(helm) || _droneQuery.HasComp(helm);

    private void NoteHelm(EntityUid grid, EntityUid goal, bool forPlayer)
    {
        if (!_farShips || forPlayer || !_grids.TryGetValue(grid, out var rec)
            || rec.Policy is not (WGStasisPolicy.NpcShip or WGStasisPolicy.Ownerless))
        {
            _flown.Add(grid);
            return;
        }

        NoteShip(rec);
        _goals.Add((rec, goal));
    }

    private void NoteShip(WGStasisGrid rec)
    {
        if (!_noted.Add(rec.Grid) || !_xformQuery.TryComp(rec.Grid, out var xform) || !_gridQuery.TryComp(rec.Grid, out var grid))
            return;

        rec.Centre = new MapCoordinates(Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(xform)), xform.MapID);
        rec.NearestSquared = float.MaxValue;
        _helmed.Add(rec);
    }

    /// <summary>Notes how far a viewer is from each ship an NPC flies.</summary>
    private void MeasureHelmed(MapId map, Vector2 position)
    {
        foreach (var rec in _helmed)
        {
            if (rec.Centre.MapId == map)
                rec.NearestSquared = MathF.Min(rec.NearestSquared, (rec.Centre.Position - position).LengthSquared());
        }
    }

    /// <summary>Decides which of the ships something flies are attended, once every viewer and mind is known.</summary>
    private void AttendHelmed()
    {
        foreach (var (rec, goal) in _goals)
        {
            var target = _xformQuery.TryComp(goal, out var xform) && xform.GridUid is { } on ? on : goal;
            if (target != rec.Grid && _distances.TryGetValue(target, out var distance) && distance <= 0f)
                _company.Add(rec.Grid);
        }

        foreach (var rec in _helmed)
        {
            var reach = rec.Far ? MathF.Min(_farWakeRange, _farRange) : _farRange;
            if (!_farShips || rec.NearestSquared <= reach * reach)
                _company.Add(rec.Grid);
        }

        foreach (var rec in _helmed)
        {
            var near = _company.Contains(rec.Grid);
            if (!near)
            {
                var ev = new WGFarShipEvent(rec.Grid);
                RaiseLocalEvent(rec.Grid, ref ev, true);
                if (!ev.FliesOn)
                {
                    _far.Add(rec.Grid);
                    if (rec.State == WGGridStasisState.Awake)
                        _helmCounts.Alone++;
                    else
                        _helmCounts.Asleep++;
                    continue;
                }
            }

            if (near)
                _helmCounts.Near++;
            else
                _helmCounts.FlyingOn++;

            (rec.Far ? _approached : _flown).Add(rec.Grid);
        }

        // Not before all are decided: a ship isn't on its way to people for chasing another that NPCs fly.
        foreach (var grid in _flown)
        {
            _distances[grid] = 0f;
        }
    }

    /// <summary>Stops a ship that has gone into stasis, keeping the way it had on. One docked to another ship drifts on with it.</summary>
    private void StopHull(WGStasisGrid rec)
    {
        if (!rec.Far || _docks.ContainsKey(rec.Grid) || !_bodyQuery.TryComp(rec.Grid, out var body)
            || body.LinearVelocity == Vector2.Zero && body.AngularVelocity == 0f)
            return;

        rec.Way = (body.LinearVelocity, body.AngularVelocity);
        _physics.SetLinearVelocity(rec.Grid, Vector2.Zero, body: body);
        _physics.SetAngularVelocity(rec.Grid, 0f, body: body);
    }

    /// <summary>Gives a stopped ship its way back as it wakes, unless it has changed map or something has moved it since.</summary>
    private void ResumeHull(WGStasisGrid rec)
    {
        var stopped = rec.Way;
        rec.Way = null;
        rec.Far = false;
        if (stopped is not { } way || !_bodyQuery.TryComp(rec.Grid, out var body) || !_xformQuery.TryComp(rec.Grid, out var xform)
            || xform.MapUid != rec.Map || body.LinearVelocity.LengthSquared() > Still * Still || MathF.Abs(body.AngularVelocity) > Still)
            return;

        _physics.SetLinearVelocity(rec.Grid, way.Linear, body: body);
        _physics.SetAngularVelocity(rec.Grid, way.Angular, body: body);
    }

    private void SampleHelmed()
    {
        HelmedGauge.WithLabels("near").Set(_helmCounts.Near);
        HelmedGauge.WithLabels("flying_on").Set(_helmCounts.FlyingOn);
        HelmedGauge.WithLabels("alone").Set(_helmCounts.Alone);
        HelmedGauge.WithLabels("asleep").Set(_helmCounts.Asleep);
    }
}
