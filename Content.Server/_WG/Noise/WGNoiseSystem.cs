using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.Noise;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Power.Generator;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Noise;

/// <summary>
/// One ledger of how loud each place is. Gunfire and blasts land in it and fade; machines that are running are counted
/// when somebody asks. Each new noise is also raised as a <see cref="WGNoiseEvent"/>.
/// </summary>
public sealed partial class WGNoiseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private PowerReceiverSystem _power = default!;

    public const float GunRange = 30f;
    public const float BlastRange = 25f;
    public const float BlastRangePerStep = 2f;
    public const float BlastRangeMax = 80f;
    public const float ThrusterRange = 10f;
    public const float GeneratorRange = 7f;

    /// <summary>An idle thruster hums at this share of a firing one, over half the distance.</summary>
    private const float IdleThruster = 0.25f;
    private const float CellSize = 8f;
    private const float Silent = 0.02f;
    private const float MaxSteadyRange = 12f;
    private static readonly TimeSpan PruneRate = TimeSpan.FromSeconds(2);

    private readonly Dictionary<MapId, Dictionary<Vector2i, Cell>> _cells = new();
    private readonly HashSet<EntityUid> _wholeGrid = new();
    private readonly HashSet<Entity<WGNoiseSourceComponent>> _sources = new();
    private readonly HashSet<Entity<ThrusterComponent>> _thrusters = new();
    private readonly HashSet<Entity<FuelGeneratorComponent>> _generators = new();
    private readonly List<Vector2i> _faded = new();
    private TimeSpan _nextPrune;
    private float _linger;
    private float _cap;

    /// <summary>The noise that has built up in one patch of a map.</summary>
    private sealed class Cell
    {
        public Vector2 Centre;
        public float Strength;
        public float Range;
        public TimeSpan Updated;
        public WGNoiseKind Kinds;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobGunHeardEvent>(OnGunHeard);
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnBlast);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGNoiseSourceComponent, ComponentStartup>(OnSourceStartup);
        SubscribeLocalEvent<WGNoiseSourceComponent, ComponentShutdown>(OnSourceShutdown);
        Subs.CVar(_cfg, WGNoiseCVars.Linger, value => _linger = Math.Max(0.1f, value), true);
        Subs.CVar(_cfg, WGNoiseCVars.Cap, value => _cap = Math.Max(0.1f, value), true);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _cells.Clear();
        _nextPrune = TimeSpan.Zero;
    }

    private void OnSourceStartup(Entity<WGNoiseSourceComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.WholeGrid)
            _wholeGrid.Add(ent);
    }

    private void OnSourceShutdown(Entity<WGNoiseSourceComponent> ent, ref ComponentShutdown args)
    {
        _wholeGrid.Remove(ent);
    }

    private void OnGunHeard(ref MobGunHeardEvent args)
    {
        MapCoordinates? toward = args.To.IsValid(EntityManager) ? _transform.ToMapCoordinates(args.To) : null;
        Make(_transform.GetMapCoordinates(args.Gun),
            args.Quiet ? MobSensesSystem.QuietGunRange : GunRange,
            WGNoiseKind.Gunfire,
            _cfg.GetCVar(WGNoiseCVars.Gunshot) * (args.Quiet ? 0.25f : 1f),
            args.Gun,
            args.User,
            toward);
    }

    private void OnBlast(ref ExplosionShockwaveEvent args)
    {
        Make(args.Epicenter,
            Math.Min(BlastRange + args.Iterations * BlastRangePerStep, BlastRangeMax),
            WGNoiseKind.Blast,
            1f,
            args.Cause);
    }

    /// <summary>Something loud happened here. It joins the ledger, fades from there, and everyone listening is told.</summary>
    public void Make(
        MapCoordinates at,
        float range,
        WGNoiseKind kind,
        float strength = 1f,
        EntityUid? source = null,
        EntityUid? user = null,
        MapCoordinates? toward = null)
    {
        if (at.MapId == MapId.Nullspace || range <= 0f || strength <= 0f)
            return;

        var now = _timing.CurTime;
        if (!_cells.TryGetValue(at.MapId, out var map))
        {
            map = new Dictionary<Vector2i, Cell>();
            _cells[at.MapId] = map;
        }

        var key = new Vector2i((int) MathF.Floor(at.Position.X / CellSize), (int) MathF.Floor(at.Position.Y / CellSize));
        if (!map.TryGetValue(key, out var cell))
        {
            cell = new Cell { Centre = at.Position, Updated = now };
            map[key] = cell;
        }

        var left = Faded(cell, now);
        var total = left + strength;
        cell.Centre = Vector2.Lerp(cell.Centre, at.Position, strength / total);
        cell.Range = left < Silent ? range : Math.Max(cell.Range, range);
        cell.Kinds = left < Silent ? kind : cell.Kinds | kind;
        cell.Strength = Math.Min(_cap, total);
        cell.Updated = now;

        var ev = new WGNoiseEvent(at, range, strength, kind, source, user, toward);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    /// How loud a place is right now: 0 is silence, about a third is one shot nearby, 1 is a hard firefight. Running
    /// machines in earshot count unless <paramref name="steady"/> is off.
    /// </summary>
    public float LoudnessAt(MapCoordinates at, bool steady = true)
    {
        var reading = Read(at, steady);
        return Math.Min(_cap, reading.Impulse + reading.Steady);
    }

    /// <summary>How loud it is for someone: nothing at all in a vacuum, which carries no sound.</summary>
    public float LoudnessFor(EntityUid listener, bool steady = true)
    {
        if (InVacuum(listener))
            return 0f;

        return LoudnessAt(_transform.GetMapCoordinates(listener), steady);
    }

    /// <summary>Whether the air around someone is too thin to carry sound.</summary>
    public bool InVacuum(EntityUid uid)
    {
        return _atmosphere.GetContainingMixture(uid) is not { } air || air.Pressure <= Atmospherics.HazardLowPressure;
    }

    /// <summary>What a place's loudness is made of: what happened there lately, and what is running nearby.</summary>
    public (float Impulse, float Steady) Read(MapCoordinates at, bool steady = true)
    {
        if (at.MapId == MapId.Nullspace)
            return (0f, 0f);

        var impulse = 0f;
        if (_cells.TryGetValue(at.MapId, out var map))
        {
            var now = _timing.CurTime;
            foreach (var cell in map.Values)
            {
                var distance = (cell.Centre - at.Position).Length();
                if (distance < cell.Range)
                    impulse += Faded(cell, now) * (1f - distance / cell.Range);
            }
        }

        return (Math.Min(_cap, impulse), steady ? Steady(at) : 0f);
    }

    private float Faded(Cell cell, TimeSpan now)
    {
        return cell.Strength * MathF.Exp(-(float) (now - cell.Updated).TotalSeconds / _linger);
    }

    /// <summary>The loudest running machine in earshot of a place.</summary>
    private float Steady(MapCoordinates at)
    {
        var loudest = 0f;
        _sources.Clear();
        _lookup.GetEntitiesInRange(at, MaxSteadyRange, _sources);
        foreach (var source in _sources)
        {
            if (!source.Comp.WholeGrid && Running(source))
                loudest = Math.Max(loudest, Falloff(source, at, source.Comp.Strength, source.Comp.Range));
        }

        if (_wholeGrid.Count > 0 && _map.TryFindGridAt(at, out var grid, out _))
        {
            foreach (var uid in _wholeGrid)
            {
                if (TryComp<WGNoiseSourceComponent>(uid, out var source)
                    && Transform(uid).GridUid == grid
                    && Running((uid, source)))
                    loudest = Math.Max(loudest, source.Strength);
            }
        }

        var thruster = _cfg.GetCVar(WGNoiseCVars.Thruster);
        if (thruster > 0f)
        {
            _thrusters.Clear();
            _lookup.GetEntitiesInRange(at, ThrusterRange, _thrusters);
            foreach (var ent in _thrusters)
            {
                if (!ent.Comp.IsOn)
                    continue;

                loudest = Math.Max(loudest, ent.Comp.Firing
                    ? Falloff(ent, at, thruster, ThrusterRange)
                    : Falloff(ent, at, thruster * IdleThruster, ThrusterRange / 2f));
            }
        }

        var generator = _cfg.GetCVar(WGNoiseCVars.Generator);
        if (generator > 0f)
        {
            _generators.Clear();
            _lookup.GetEntitiesInRange(at, GeneratorRange, _generators);
            foreach (var ent in _generators)
            {
                if (ent.Comp.On)
                    loudest = Math.Max(loudest, Falloff(ent, at, generator, GeneratorRange));
            }
        }

        return loudest;
    }

    private bool Running(Entity<WGNoiseSourceComponent> source)
    {
        return source.Comp.Enabled && (!source.Comp.NeedsPower || _power.IsPowered(source));
    }

    private float Falloff(EntityUid source, MapCoordinates at, float strength, float range)
    {
        var distance = (_transform.GetWorldPosition(source) - at.Position).Length();
        return distance >= range ? 0f : strength * (1f - distance / range);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextPrune)
            return;

        _nextPrune = now + PruneRate;
        foreach (var map in _cells.Values)
        {
            _faded.Clear();
            foreach (var (key, cell) in map)
            {
                if (Faded(cell, now) < Silent)
                    _faded.Add(key);
            }

            foreach (var key in _faded)
            {
                map.Remove(key);
            }
        }
    }
}
