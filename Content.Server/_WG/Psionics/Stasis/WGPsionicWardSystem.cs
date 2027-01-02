using System.Diagnostics.CodeAnalysis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Stasis;

/// <summary>
/// Ward: a still pane across an opening, from whatever closes it on one side to whatever closes it on the other. Air stops at
/// it and nothing else does. A blast breaks it. A psion keeps one at a time.
/// </summary>
public sealed partial class WGPsionicWardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId PaneProto = "WGPsionicWardPane";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>The psion's last ward, whose place in the opening counts as open while the next one is measured.</summary>
    private readonly Dictionary<EntityUid, (EntityUid? Grid, Vector2i Tile)> _last = new();
    private readonly HashSet<EntityUid> _ended = new();
    private TimeSpan _nextCheck;

    /// <summary>Raises a ward across the opening a spot is in. False, with why, if nothing there can be closed.</summary>
    public bool Raise(EntityUid psion, EntityCoordinates at, TimeSpan time, int widest, Color colour, out string? refusal)
    {
        refusal = null;
        FindLast(psion);
        if (!TryFloor(at, out var grid, out var tile))
            refusal = Loc.GetString("wg-psionics-ward-no-floor");
        else if (Shut(grid, tile))
            refusal = Loc.GetString("wg-psionics-ward-shut");
        else if (!TrySpan(grid, tile, widest, out var tiles, out var across))
            refusal = Loc.GetString("wg-psionics-ward-open", ("widest", widest));
        else
            Raise(psion, grid, tiles, across, _timing.CurTime + time, colour);

        return refusal == null;
    }

    private void Raise(EntityUid psion, Entity<MapGridComponent> grid, List<Vector2i> tiles, bool across, TimeSpan until, Color colour)
    {
        foreach (var pane in _last.Keys)
        {
            Del(pane);
        }

        foreach (var tile in tiles)
        {
            var pane = SpawnAttachedTo(PaneProto, _map.GridTileToLocal(grid, grid.Comp, tile));
            var ward = EnsureComp<WGPsionicWardComponent>(pane);
            ward.Until = until;
            ward.Across = across;
            ward.Colour = colour;
            ward.Psion = psion;
            Dirty(pane, ward);
        }
    }

    /// <summary>The tile of floor a spot is on, if there is one there for a pane to stand on.</summary>
    private bool TryFloor(EntityCoordinates at, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        if (_transform.GetGrid(at) is not { } uid || !TryComp<MapGridComponent>(uid, out var comp))
            return false;

        grid = (uid, comp);
        tile = _map.TileIndicesFor(uid, comp, at);
        return Stands(grid, tile);
    }

    /// <summary>Finds the psion's last ward, which goes only once there is another to take its place.</summary>
    private void FindLast(EntityUid psion)
    {
        _last.Clear();
        var query = EntityQueryEnumerator<WGPsionicWardComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ward, out var xform))
        {
            if (ward.Psion == psion)
                _last[uid] = (xform.GridUid, _transform.GetGridTilePositionOrDefault((uid, xform)));
        }
    }

    /// <summary>The narrower of the two ways across the opening, if either is closed at both ends.</summary>
    private bool TrySpan(Entity<MapGridComponent> grid, Vector2i tile, int widest, [NotNullWhen(true)] out List<Vector2i>? tiles, out bool across)
    {
        var eastWest = Span(grid, tile, new Vector2i(1, 0), widest);
        var northSouth = Span(grid, tile, new Vector2i(0, 1), widest);
        across = eastWest != null && (northSouth == null || eastWest.Count <= northSouth.Count);
        tiles = across ? eastWest : northSouth;
        return tiles != null;
    }

    /// <summary>Every open tile in a line through this one, or null if it is too long or runs out over nothing.</summary>
    private List<Vector2i>? Span(Entity<MapGridComponent> grid, Vector2i tile, Vector2i step, int widest)
    {
        var tiles = new List<Vector2i> { tile };
        foreach (var way in new[] { step, -step })
        {
            for (var next = tile + way; !Shut(grid, next); next += way)
            {
                if (tiles.Count >= widest || !Stands(grid, next))
                    return null;

                tiles.Add(next);
            }
        }

        return tiles;
    }

    /// <summary>Whether something on a tile already keeps air out on every side.</summary>
    private bool Shut(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _atmosphere.IsTileAirBlocked(grid, tile, mapGridComp: grid.Comp) && !_last.ContainsValue((grid.Owner, tile));
    }

    /// <summary>Whether there is anything on a tile for a pane to stand on.</summary>
    private bool Stands(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _map.TryGetTileRef(grid, grid.Comp, tile, out var under) && !under.Tile.IsEmpty;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        var query = EntityQueryEnumerator<WGPsionicWardComponent>();
        while (query.MoveNext(out var uid, out var ward))
        {
            if (now < ward.Until)
                continue;

            QueueDel(uid);
            if (ward.Psion is { } psion)
                _ended.Add(psion);
        }

        foreach (var psion in _ended)
        {
            if (!TerminatingOrDeleted(psion))
                _popup.PopupEntity(Loc.GetString("wg-psionics-ward-gone"), psion, psion);
        }

        _ended.Clear();
    }
}
