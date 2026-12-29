using Content.Server._WG.Performance;
using Content.Shared._WG.CodaSites;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;

namespace Content.Server._WG.CodaSites;

/// <summary>
/// The sites a map starts with are loaded one at a time, a little a tick (<see cref="WGGridLoadSystem"/>), and placed
/// once they are whole. The Echo alone, a copy of Central, held the server for over half a second in one call.
/// </summary>
public sealed partial class WGCodaSiteSystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private WGGridDeleteSystem _gridDeletes = default!;
    [Dependency] private WGGridLoadSystem _gridLoads = default!;

    private Loading? _loading;

    private sealed record Loading(EntityUid Map, WGCodaSitePrototype Site, WGGridLoad Load);

    /// <summary>Starts loading a site for a map. False if there is no room for it there.</summary>
    private bool BeginPlace(EntityUid map, WGCodaSitePrototype site)
    {
        if (!TryFindSpot(map, site, out _))
            return false;

        var path = PickFile(site);
        var reading = site.WholeMap
            ? WGGridFileReader.GridOf(WGGridFileReader.ReadMapAsync(_resources, path))
            : WGGridFileReader.ReadAsync(_resources, path);
        _loading = new Loading(map, site, _gridLoads.Begin(path.ToString(), reading));
        return true;
    }

    /// <summary>Places the site being loaded once it is whole.</summary>
    private void StepLoading(TimeSpan now)
    {
        if (_loading is not { } loading || !loading.Load.Finished)
            return;

        _loading = null;
        var (map, site, load) = loading;
        if (TerminatingOrDeleted(map) || SiteOn(map, site.ID) != null)
        {
            Discard(load);
            return;
        }

        // A map of several grids can't be loaded in steps; it goes in whole, as a site placed by command does.
        if (load.State == WGGridLoadState.Failed)
        {
            if (TryPlace(map, site, out _))
                _placed.Add((map, site.ID));
            else
                NoteFailedTry(map, site, now);
            return;
        }

        // Looked for again: something may have moved in while it loaded.
        if (load.Grid is not { } grid || !TryFindSpot(map, site, out var position)
            || !_gridLoads.Place(load, new EntityCoordinates(map, Transform(grid).LocalPosition + position)))
        {
            Discard(load);
            NoteFailedTry(map, site, now);
            return;
        }

        SetUpSite(map, site, grid, position);
        _placed.Add((map, site.ID));
    }

    private void Discard(WGGridLoad load)
    {
        if (load.Grid is { } grid)
            _gridDeletes.TryQueueDel(grid);

        _gridLoads.Abort(load);
    }
}