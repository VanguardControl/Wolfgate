using Content.Server._NF.GameRule;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.GhostEvents;

// What the places of events are called, and which of them a ghost may be told of.
public sealed partial class WGLivePeopleSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;

    /// <summary>
    /// Reports an event aboard a grid. A cloaked ship gives nothing away, and what happens at a station whose own warp
    /// is for admins only is for them only too, as is an event whose line names such a station as <paramref name="other"/>.
    /// </summary>
    public void Report(EntityUid? grid, string key, EntityUid target, LocId title, string? detail, WGLiveEventKind kind, WGLiveEventUrgency urgency,
        TimeSpan lasts, EntityUid? other = null)
    {
        if (grid is { } hull && Cloaked(hull))
        {
            _events.End(key);
            return;
        }

        _events.Report(key, new WGLiveEvent(target, title, detail, urgency, _timing.CurTime, AdminPlace(grid) || AdminPlace(other), kind), lasts);
    }

    /// <summary>Whether a ship hides from radar altogether.</summary>
    public bool Cloaked(EntityUid grid)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
    }

    /// <summary>Whether a grid is a point of interest ordinary ghosts have no warp to.</summary>
    public bool AdminPlace(EntityUid? grid)
    {
        return TryComp<WGTradeStationComponent>(grid, out var station)
               && _proto.TryIndex<PointOfInterestPrototype>(station.Id, out var poi) && poi.HideWarp;
    }

    /// <summary>Whether a grid is a station, an outpost or another space point of interest.</summary>
    public bool IsStation(EntityUid grid)
    {
        return !HasComp<ShuttleDeedComponent>(grid) && (HasComp<WGTradeStationComponent>(grid) || _ships.IsStation(grid));
    }

    /// <summary>Whether a grid is somebody's: a ship, a station, or anything with a player aboard. Rocks, wrecks and open ground aren't.</summary>
    public bool IsVessel(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) && !HasComp<MapComponent>(grid)
               && (HasComp<ShuttleDeedComponent>(grid) || HasComp<WGEncounterGridComponent>(grid) || CountAboard(grid) > 0 || IsStation(grid));
    }

    /// <summary>A grid's name, unless it is a ship that hides its label.</summary>
    public string GridName(EntityUid grid)
    {
        var hidden = TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & (IFFFlags.Hide | IFFFlags.HideLabel)) != 0 && !IsStation(grid);
        var name = hidden ? string.Empty : Name(grid);
        return name.Length > 0 ? name : Loc.GetString("wg-live-event-unknown-ship");
    }

    /// <summary>What a <see cref="WGLivePerson.Place"/> is called.</summary>
    public string PlaceName(EntityUid place)
    {
        return TryComp<WGPoiSignalComponent>(place, out var signal) ? Loc.GetString(signal.Name) : GridName(place);
    }

    /// <summary>The site or grid something is at: see <see cref="WGLivePerson.Place"/>.</summary>
    public EntityUid? PlaceOf(TransformComponent xform)
    {
        if (xform.GridUid is { } grid && grid != xform.MapUid)
            return grid;

        if (!TryComp<WGPlanetPoiComponent>(xform.MapUid, out var pois))
            return null;

        var position = _transform.GetWorldPosition(xform);
        var x = (int) MathF.Floor(position.X);
        var y = (int) MathF.Floor(position.Y);
        foreach (var site in pois.Sites)
        {
            var bounds = site.Bounds;
            if (x >= bounds.Left && x < bounds.Right && y >= bounds.Bottom && y < bounds.Top && !TerminatingOrDeleted(site.Signal))
                return site.Signal;
        }

        return null;
    }
}
