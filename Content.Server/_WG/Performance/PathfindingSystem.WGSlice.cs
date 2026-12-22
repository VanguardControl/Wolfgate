using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server.NPC.Pathfinding;

/// <summary>Server cvars for building a large navmesh over several ticks.</summary>
[CVarDefs]
public sealed class WGPathfindingSliceCVars
{
    /// <summary>
    /// Navmesh chunks built a tick for grids that are off planets, such as a ship or station just loaded; 0 builds every
    /// changed chunk at once, as upstream does. A few changed chunks on a built grid never wait.
    /// </summary>
    public static readonly CVarDef<int> GridChunkBudget =
        CVarDef.Create("wg.pathfinding.grid_chunk_budget", 48, CVar.SERVERONLY);
}

/// <summary>
/// Builds a large navmesh off planets over several ticks, round those aboard first. Paths asked for on such a grid wait
/// until it is done.
/// </summary>
public sealed partial class PathfindingSystem
{
    /// <summary>Changed chunks on a built grid that are always rebuilt at once: doors, walls, an explosion.</summary>
    private const int WgAtOnce = 16;

    /// <summary>How long after its build began a grid still holds up the paths asked for on it.</summary>
    private static readonly TimeSpan WgSliceWait = TimeSpan.FromSeconds(5);

    /// <summary>Grids with chunks put off to a later tick, and until when the paths on them wait.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _wgSliced = new();

    private int _wgGridBudget;
    private int _wgGridLeft;

    /// <summary>Starts a tick's budget and forgets the sliced grids that are gone or done.</summary>
    private void WgBeginSlices()
    {
        _wgGridLeft = _wgGridBudget;
        foreach (var grid in _wgSliced.Keys)
        {
            if (!TryComp<GridPathfindingComponent>(grid, out var comp) || comp.DirtyChunks.Count == 0)
                _wgSliced.Remove(grid);
        }
    }

    /// <summary>Fills <see cref="_wgBuild"/> with the dirty chunks of a grid off planets to build this tick.</summary>
    private void WgSliceGrid(EntityUid grid, GridPathfindingComponent comp)
    {
        var dirty = comp.DirtyChunks.Count;
        var everyday = dirty <= WgAtOnce && comp.Chunks.Count > 0 && !_wgSliced.ContainsKey(grid);
        if (_wgGridBudget <= 0 || everyday || dirty <= _wgGridLeft)
        {
            _wgGridLeft = Math.Max(0, _wgGridLeft - dirty);
            _wgBuild.AddRange(comp.DirtyChunks);
            _wgSliced.Remove(grid);
            return;
        }

        _wgSliced.TryAdd(grid, _timing.CurTime + WgSliceWait);
        // Due next tick. One left in the past would be put off by the whole cooldown at the next change to the grid.
        comp.NextUpdate = _timing.CurTime + _timing.TickPeriod;
        if (_wgGridLeft == 0)
            return;

        WgInterest(grid, aboard: true);
        _wgNear.Clear();
        _wgPicked.Clear();
        if (_wgInterest.Count > 0)
            WgNearDirty(comp);

        _wgNear.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < _wgNear.Count && _wgBuild.Count < _wgGridLeft; i++)
        {
            _wgBuild.Add(_wgNear[i].Origin);
        }

        foreach (var origin in comp.DirtyChunks)
        {
            if (_wgBuild.Count >= _wgGridLeft)
                break;

            if (!_wgPicked.Contains(origin))
                _wgBuild.Add(origin);
        }

        _wgGridLeft = 0;
    }

    /// <summary>
    /// Holds back the requests about to run that start or end on a grid still being built. Called on the main thread,
    /// after <see cref="WgHoldForGround"/>.
    /// </summary>
    private void WgHoldForSlices(int amount)
    {
        if (_wgSliced.Count == 0)
            return;

        for (var i = 0; i < amount; i++)
        {
            var request = _pathRequests[i];
            if (request.Started || request.Task.IsCompleted)
                continue;

            if (WgStillBuilding(request.Start) || request is AStarPathRequest astar && WgStillBuilding(astar.End))
                _wgHeld.Add(request);
        }
    }

    private bool WgStillBuilding(EntityCoordinates at)
    {
        return _transform.GetGrid(at) is { } grid && _wgSliced.TryGetValue(grid, out var until) && _timing.CurTime < until;
    }
}
