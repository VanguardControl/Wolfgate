using Content.Server.Singularity.Events;
using Content.Shared.Emp;
using Content.Shared.Research.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.BoltedResearch;

/// <summary>
/// Keeps a bolted research machine from singularities and EMPs, and puts one that comes loose back on its spot, floor
/// and all. Damage, tools, wires and acid are stopped by the components on its prototype.
/// </summary>
public sealed partial class WGBoltedResearchSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _moved = new();
    private readonly List<EntityUid> _returning = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBoltedResearchComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBoltedResearchComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<WGBoltedResearchComponent, EmpAttemptEvent>(OnEmpAttempt);
        SubscribeLocalEvent<WGBoltedResearchComponent, EventHorizonAttemptConsumeEntityEvent>(OnConsumeAttempt);
    }

    /// <summary>Whether a grid has a bolted research machine on it or belonging to it, so it mustn't be deleted.</summary>
    public bool HoldsBolted(EntityUid grid)
    {
        var query = AllEntityQuery<WGBoltedResearchComponent, TransformComponent>();
        while (query.MoveNext(out _, out var comp, out var xform))
        {
            if (comp.Grid == grid || xform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a machine is bolted to this tile. Warheads and blasts leave such a floor, which also keeps the grid from
    /// being emptied and so deleted.
    /// </summary>
    public bool KeepsFloor(EntityUid grid, Vector2i indices)
    {
        var query = AllEntityQuery<WGBoltedResearchComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (comp.Grid == grid && comp.Indices == indices)
                return true;
        }

        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_moved.Count == 0)
            return;

        // Putting one back raises the anchor event again, so work from a copy.
        _returning.AddRange(_moved);
        _moved.Clear();

        // Servers first: a machine links to a server as it comes back to the grid, and finds none that is still away.
        PutBackAll(servers: true);
        PutBackAll(servers: false);

        _returning.Clear();
    }

    private void PutBackAll(bool servers)
    {
        foreach (var uid in _returning)
        {
            if (HasComp<ResearchServerComponent>(uid) == servers && TryComp<WGBoltedResearchComponent>(uid, out var comp))
                PutBack((uid, comp));
        }
    }

    private void OnMapInit(Entity<WGBoltedResearchComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        ent.Comp.Grid = grid;
        ent.Comp.Indices = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        ent.Comp.Position = xform.LocalPosition;
        ent.Comp.Rotation = xform.LocalRotation;
        ent.Comp.Floor = _map.GetTileRef(grid, gridComp, ent.Comp.Indices).Tile;
    }

    /// <summary>Its floor went, the grid split under it or something moved it. The move is still under way, so wait.</summary>
    private void OnAnchorChanged(Entity<WGBoltedResearchComponent> ent, ref AnchorStateChangedEvent args)
    {
        _moved.Add(ent);
    }

    private void OnEmpAttempt(Entity<WGBoltedResearchComponent> ent, ref EmpAttemptEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>Also protects the floor under it: a singularity takes no tile that holds something it can't eat.</summary>
    private void OnConsumeAttempt(Entity<WGBoltedResearchComponent> ent, ref EventHorizonAttemptConsumeEntityEvent args)
    {
        args.Cancelled = true;
    }

    private void PutBack(Entity<WGBoltedResearchComponent> ent)
    {
        if (TerminatingOrDeleted(ent)
            || ent.Comp.Grid is not { } grid
            || TerminatingOrDeleted(grid)
            || !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            return;
        }

        var xform = Transform(ent);
        if (xform.Anchored && xform.GridUid == grid && xform.LocalPosition == ent.Comp.Position)
            return;

        if (_map.GetTileRef(grid, gridComp, ent.Comp.Indices).Tile.IsEmpty)
        {
            // A tile laid with nothing round it would split off as its own grid and take the machine with it.
            var canSplit = gridComp.CanSplit;
            gridComp.CanSplit = false;
            _map.SetTile(grid, gridComp, ent.Comp.Indices, ent.Comp.Floor);
            gridComp.CanSplit = canSplit;
        }

        if (xform.Anchored)
            _transform.Unanchor(ent, xform);

        _transform.SetCoordinates(ent, xform, new EntityCoordinates(grid, ent.Comp.Position), ent.Comp.Rotation);
        _transform.AnchorEntity(ent.Owner, (grid, gridComp));
    }
}
