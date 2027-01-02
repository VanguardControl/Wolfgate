using Content.Server._WG.AsfWatch;
using Content.Shared._WG.Asf;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Popups;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Asf;

/// <summary>Keeps every Ephemeris pointed home, or to the nearest Vesper where home is out of reach.</summary>
public sealed partial class WGEphemerisSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>How often the needles are set. The arrow itself follows its holder every frame.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How far a target moves before the new place is sent.</summary>
    private const float Slack = 0.5f;

    private readonly List<MapCoordinates> _homes = new();
    private readonly List<MapCoordinates> _vespers = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEphemerisComponent, UseInHandEvent>(OnUse);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGEphemerisComponent, WGBearingComponent>();
        var found = false;
        while (query.MoveNext(out var uid, out var ephemeris, out var bearing))
        {
            if (!found)
                FindTargets();
            found = true;
            Point((uid, ephemeris, bearing));
        }
    }

    /// <summary>Swings the needle between home and the nearest Vesper, where there are both.</summary>
    private void OnUse(Entity<WGEphemerisComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<WGBearingComponent>(ent, out var bearing))
            return;

        args.Handled = true;
        FindTargets();
        var here = _transform.GetMapCoordinates(ent);
        var home = Nearest(_homes, here) != null;
        var vesper = Nearest(_vespers, here) != null;
        if (home && vesper)
            ent.Comp.PrefersVesper = !ent.Comp.PrefersVesper;

        Point((ent, ent.Comp, bearing));
        var message = (home, vesper) switch
        {
            (false, false) => "wg-asf-ephemeris-nothing",
            (true, false) => "wg-asf-ephemeris-only-home",
            (false, true) => "wg-asf-ephemeris-only-vesper",
            _ => ent.Comp.PrefersVesper ? "wg-asf-ephemeris-to-vesper" : "wg-asf-ephemeris-to-home",
        };
        _popup.PopupEntity(Loc.GetString(message), ent, args.User);
    }

    private void FindTargets()
    {
        _homes.Clear();
        _vespers.Clear();

        var stations = EntityQueryEnumerator<WGWatchStationComponent, StationDataComponent>();
        while (stations.MoveNext(out var uid, out _, out var data))
        {
            if (_station.GetLargestGrid((uid, data)) is { } grid && TryComp<MapGridComponent>(grid, out var comp))
                _homes.Add(_transform.ToMapCoordinates(new EntityCoordinates(grid, comp.LocalAABB.Center)));
        }

        var vespers = EntityQueryEnumerator<WGVesperComponent, TransformComponent>();
        while (vespers.MoveNext(out var uid, out _, out var xform))
        {
            if (_toggle.IsActivated(uid) && !_container.IsEntityInContainer(uid))
                _vespers.Add(_transform.GetMapCoordinates(uid, xform));
        }
    }

    private void Point(Entity<WGEphemerisComponent, WGBearingComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        var home = Nearest(_homes, here);
        var vesper = Nearest(_vespers, here);
        var toVesper = vesper != null && (home == null || ent.Comp1.PrefersVesper);
        var target = toVesper ? vesper : home;
        LocId? label = target == null ? null : toVesper ? "wg-asf-ephemeris-vesper" : "wg-asf-ephemeris-home";

        var bearing = ent.Comp2;
        if (bearing.Label == label && Same(bearing.Target, target))
            return;

        bearing.Target = target;
        bearing.Label = label;
        Dirty(ent, bearing);
    }

    private static bool Same(MapCoordinates? a, MapCoordinates? b)
    {
        if (a is not { } from || b is not { } to)
            return a == null && b == null;
        return from.MapId == to.MapId && (from.Position - to.Position).LengthSquared() < Slack * Slack;
    }

    private static MapCoordinates? Nearest(List<MapCoordinates> places, MapCoordinates here)
    {
        MapCoordinates? nearest = null;
        var best = float.MaxValue;
        foreach (var place in places)
        {
            var distance = (place.Position - here.Position).LengthSquared();
            if (place.MapId != here.MapId || distance >= best)
                continue;
            best = distance;
            nearest = place;
        }

        return nearest;
    }
}
