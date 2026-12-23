using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.FarCall;
using Content.Shared.Atmos;
using Content.Shared.Localizations;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Map;

namespace Content.Server._WG.FarCall;

/// <summary>How far a call gets, and from where a listener hears it come.</summary>
public sealed partial class WGFarCallSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Pressure in kPa under which there is too little air to carry a sound.</summary>
    private const float MinPressure = 10f;

    /// <summary>
    /// How much of the call's range the way to a listener takes, or null if it doesn't get there. Walls muffle it and
    /// space between two hulls stops it. Inside one hull it goes round an open stretch as if that were a wall.
    /// </summary>
    public float? Reach(EntityUid caller, EntityUid listener, WGFarCallPrototype call)
    {
        var from = _transform.GetMapCoordinates(caller);
        var to = _transform.GetMapCoordinates(listener);
        if (from.MapId != to.MapId || from.MapId == MapId.Nullspace)
            return null;

        var offset = to.Position - from.Position;
        var distance = offset.Length();
        if (distance > call.Range || !HasAir(caller) || !HasAir(listener))
            return null;

        var map = Transform(caller).MapUid;
        var sameHull = Transform(caller).GridUid is { } hull && hull == Transform(listener).GridUid;
        var used = distance;
        for (var step = 1; step < distance; step++)
        {
            var point = new MapCoordinates(from.Position + offset * (step / distance), from.MapId);
            var tile = Vector2i.Zero;
            EntityUid? grid = null;
            if (_map.TryFindGridAt(point, out var found, out var gridComp))
            {
                grid = found;
                tile = _map.TileIndicesFor(found, gridComp, point);
            }

            if (grid == null || !_atmosphere.IsTileAirBlocked(grid.Value, tile))
            {
                if (Carries(_atmosphere.GetTileMixture(grid, map, tile)))
                    continue;

                if (!sameHull)
                    return null;
            }

            used += call.WallLoss;
            if (used > call.Range)
                return null;
        }

        return used;
    }

    /// <summary>
    /// The way from one body to another as the first one's player sees it on screen, up being north, or null if they
    /// are on top of each other.
    /// </summary>
    public Direction? WayTo(EntityUid from, EntityUid to)
    {
        return WayTo(from, _transform.GetWorldPosition(to) - _transform.GetWorldPosition(from));
    }

    /// <summary>The way of an offset in the world as a player sees it on screen, or null if it is too short to have one.</summary>
    public Direction? WayTo(EntityUid viewer, Vector2 offset)
    {
        if (offset.LengthSquared() < 1f)
            return null;

        if (TryComp<InputMoverComponent>(viewer, out var mover))
            offset = (-_mover.GetParentGridAngle(mover)).RotateVec(offset);

        return offset.GetDir();
    }

    private bool HasAir(EntityUid uid)
    {
        return Carries(_atmosphere.GetContainingMixture(uid));
    }

    private static bool Carries(GasMixture? air)
    {
        return air != null && air.Pressure >= MinPressure;
    }

    private string Where(EntityUid listener, EntityUid caller, float used, WGFarCallPrototype call)
    {
        if (WayTo(listener, caller) is not { } way)
            return Loc.GetString("wg-far-call-where-here");

        var share = used / call.Range;
        return Loc.GetString("wg-far-call-where",
            ("direction", ContentLocalizationManager.FormatDirection(way).ToLowerInvariant()),
            ("distance", share < 0.25f ? "near" : share < 0.6f ? "off" : "far"));
    }
}
