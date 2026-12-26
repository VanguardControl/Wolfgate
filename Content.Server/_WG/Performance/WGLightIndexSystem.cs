using System.Numerics;
using Content.Shared.GameTicking;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for working out how much light falls on a mob.</summary>
[CVarDefs]
public sealed class WGLightIndexCVars
{
    /// <summary>
    /// How old the filing of lit lights by square may be when light on a mob is worked out, in seconds. A light switched
    /// on or spawned counts at once. 0 looks up everything in range each time.
    /// </summary>
    public static readonly CVarDef<float> MaxAge =
        CVarDef.Create("wg.perf.light_index_seconds", 1f, CVar.SERVERONLY);
}

/// <summary>
/// Files the switched-on lights by grid and square, so working out the light on a mob looks at lights only instead of
/// every wall, cable and pocketed item within ten metres.
/// </summary>
// Squares are in each grid's own frame, so a moving ship keeps its lamps filed.
public sealed partial class WGLightIndexSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float CellSize = 8f;

    /// <summary>How far past its range a search looks for lights carried off since they were filed, in metres.</summary>
    private const float MoveSlack = 5f;

    /// <summary>How far out of range a light's middle may be, as its body can reach into range.</summary>
    private const float BodyReach = 0.5f;

    private readonly Dictionary<(EntityUid Root, Vector2i Cell), List<Entity<PointLightComponent>>> _cells = new();

    /// <summary>Lights switched on or spawned since the last filing, which every search looks at.</summary>
    private readonly HashSet<Entity<PointLightComponent>> _new = new();

    private readonly HashSet<Entity<PointLightComponent>> _scratch = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private EntityQuery<TransformComponent> _xformQuery;
    private TimeSpan _age;
    private TimeSpan _filedAt;
    private TimeSpan _refileAt;

    public override void Initialize()
    {
        base.Initialize();
        _xformQuery = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<PointLightComponent, PointLightToggleEvent>(OnToggle);
        SubscribeLocalEvent<PointLightComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        Subs.CVar(_cfg, WGLightIndexCVars.MaxAge, value =>
        {
            _age = TimeSpan.FromSeconds(value);
            Reset();
        }, true);
    }

    private void Reset()
    {
        _refileAt = TimeSpan.Zero;
        _cells.Clear();
        _new.Clear();
    }

    private void OnToggle(Entity<PointLightComponent> ent, ref PointLightToggleEvent args)
    {
        if (args.Enabled)
            Note(ent);
    }

    private void OnMapInit(Entity<PointLightComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Enabled)
            Note(ent);
    }

    private void Note(Entity<PointLightComponent> ent)
    {
        // With the filing out of date the next search files everything again anyway.
        if (_age > TimeSpan.Zero && _timing.CurTime < _refileAt)
            _new.Add(ent);
    }

    /// <summary>
    /// Adds the switched-on lights within range of a point, carried and shut-away ones included. Each is listed once.
    /// </summary>
    public void GetLights(MapCoordinates at, float range, List<Entity<PointLightComponent>> result)
    {
        if (_age <= TimeSpan.Zero)
        {
            _scratch.Clear();
            _lookup.GetEntitiesInRange(at, range, _scratch, LookupFlags.All | LookupFlags.Approximate);
            foreach (var light in _scratch)
            {
                if (light.Comp.Enabled)
                    result.Add(light);
            }

            return;
        }

        if (!_map.TryGetMap(at.MapId, out var map))
            return;

        var now = _timing.CurTime;
        if (now >= _refileAt || now < _filedAt)
            Refile(now);

        var reach = new Vector2(range + MoveSlack, range + MoveSlack);
        _grids.Clear();
        _map.FindGridsIntersecting(at.MapId, new Box2(at.Position - reach, at.Position + reach), ref _grids, approx: true,
            includeMap: false);
        foreach (var grid in _grids)
        {
            // A planet is its own map's grid and is searched below.
            if (grid.Owner != map.Value)
                Search(grid.Owner, at, range, result);
        }

        Search(map.Value, at, range, result);
        foreach (var light in _new)
        {
            if (InRange(light, at, range))
                result.Add(light);
        }
    }

    private void Search(EntityUid root, MapCoordinates at, float range, List<Entity<PointLightComponent>> result)
    {
        var centre = Vector2.Transform(at.Position, _transform.GetInvWorldMatrix(root));
        var extent = new Vector2(range + MoveSlack, range + MoveSlack);
        var min = Cell(centre - extent);
        var max = Cell(centre + extent);
        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (!_cells.TryGetValue((root, new Vector2i(x, y)), out var lights))
                continue;

            foreach (var light in lights)
            {
                // One switched off and on again since is listed with the new ones.
                if (InRange(light, at, range) && !_new.Contains(light))
                    result.Add(light);
            }
        }
    }

    private bool InRange(Entity<PointLightComponent> light, MapCoordinates at, float range)
    {
        if (light.Comp.Deleted
            || !light.Comp.Enabled
            || !_xformQuery.TryGetComponent(light.Owner, out var xform)
            || xform.MapID != at.MapId)
            return false;

        var reach = range + BodyReach;
        return (_transform.GetWorldPosition(xform) - at.Position).LengthSquared() <= reach * reach;
    }

    private static Vector2i Cell(Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X / CellSize), (int) MathF.Floor(local.Y / CellSize));
    }

    /// <summary>Files every switched-on light where it is.</summary>
    private void Refile(TimeSpan now)
    {
        _filedAt = now;
        _refileAt = now + _age;
        _new.Clear();
        foreach (var (key, lights) in _cells)
        {
            // Nothing shone here last time, so let the square go.
            if (lights.Count == 0)
                _cells.Remove(key);
            else
                lights.Clear();
        }

        var query = AllEntityQuery<PointLightComponent>();
        while (query.MoveNext(out var uid, out var light))
        {
            if (!light.Enabled
                || !_xformQuery.TryGetComponent(uid, out var xform)
                || (xform.GridUid ?? xform.MapUid) is not { } root)
                continue;

            var local = xform.ParentUid == root
                ? xform.LocalPosition
                : Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(root));
            var key = (root, Cell(local));
            if (!_cells.TryGetValue(key, out var cell))
                _cells[key] = cell = new List<Entity<PointLightComponent>>();

            cell.Add((uid, light));
        }
    }
}
