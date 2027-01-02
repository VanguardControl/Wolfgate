using Content.Shared._Mono.GridEdgeMarker;
using Content.Shared._WG.RadarEdges;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.RadarEdges;

/// <summary>Keeps each grid's <see cref="WGRadarEdgesComponent"/> in step with the radar edge markers on it.</summary>
public sealed partial class WGRadarEdgesSystem : EntitySystem
{
    /// <summary>Grids whose markers changed since the last tick.</summary>
    private readonly HashSet<EntityUid> _changed = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridEdgeMarkerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<GridEdgeMarkerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<GridEdgeMarkerComponent, MoveEvent>(OnMove);
    }

    private void OnStartup(Entity<GridEdgeMarkerComponent> ent, ref ComponentStartup args)
    {
        _changed.Add(Transform(ent).ParentUid);
    }

    private void OnShutdown(Entity<GridEdgeMarkerComponent> ent, ref ComponentShutdown args)
    {
        _changed.Add(Transform(ent).ParentUid);
    }

    private void OnMove(Entity<GridEdgeMarkerComponent> ent, ref MoveEvent args)
    {
        _changed.Add(args.OldPosition.EntityId);
        _changed.Add(args.NewPosition.EntityId);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_changed.Count == 0)
            return;

        var edges = new Dictionary<EntityUid, List<WGRadarEdge>>();
        foreach (var grid in _changed)
        {
            if (HasComp<MapGridComponent>(grid) && !TerminatingOrDeleted(grid))
                edges[grid] = new List<WGRadarEdge>();
        }

        _changed.Clear();
        if (edges.Count == 0)
            return;

        // All, not just unpaused: the maps of a mapping session are paused.
        var query = AllEntityQuery<GridEdgeMarkerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marker, out var xform))
        {
            if (TerminatingOrDeleted(uid) || !edges.TryGetValue(xform.ParentUid, out var list))
                continue;

            list.Add(new WGRadarEdge(
                xform.LocalPosition + xform.LocalRotation.RotateVec(marker.Begin),
                xform.LocalPosition + xform.LocalRotation.RotateVec(marker.End)));
        }

        foreach (var (grid, list) in edges)
        {
            var comp = EnsureComp<WGRadarEdgesComponent>(grid);
            comp.Edges = list;
            comp.Version++;
            Dirty(grid, comp);
        }
    }
}
