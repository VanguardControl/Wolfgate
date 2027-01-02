using System.Linq;
using System.Numerics;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._NF.CCVar;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.GameRule;

/// <summary>Points of interest placed across the sector from another, and ones that share its map with other staff.</summary>
public sealed partial class PointOfInterestSystem
{
    [Dependency] private SharedMapSystem _wgMaps = default!;
    [Dependency] private SharedTransformSystem _wgTransform = default!;

    /// <summary>How far an opposite spot keeps from a planet, in metres: the reach of a planet's gravity well.</summary>
    public const float WgPlanetClearance = 2000f;

    /// <summary>The most an opposite spot swings round the core to find clear space, in degrees.</summary>
    public const int WgMaxSwing = 20;

    /// <summary>Puts the points of interest that sit opposite another after the ones they may sit opposite of.</summary>
    private static List<PointOfInterestPrototype> WgOppositesLast(List<PointOfInterestPrototype> protos)
    {
        return protos.OrderBy(proto => proto.OppositeOf != null).ToList();
    }

    /// <summary>Where a point of interest goes: across from the one it sits opposite of, else a random spot in its range.</summary>
    private Vector2 WgPickSpot(MapId map, PointOfInterestPrototype proto)
    {
        if (proto.OppositeOf is { } other)
        {
            if (WgPlacedAt(map, other) is { } placed)
                return WgOppositeSpot(map, proto, placed);

            Log.Warning($"{proto.ID} sits opposite {other}, which isn't in the sector; placing it at random.");
        }

        return GetRandomPOICoord(proto.MinimumDistance, proto.MaximumDistance);
    }

    /// <summary>
    /// The spot across the core from a position, at its distance or the nearest the point of interest allows. It swings
    /// round the core a degree at a time until it is clear of stations and planets.
    /// </summary>
    public Vector2 WgOppositeSpot(MapId map, PointOfInterestPrototype proto, Vector2 from)
    {
        var distance = Math.Clamp(from.Length(), proto.MinimumDistance, proto.MaximumDistance);
        var across = new Angle(-from);
        var clearance = MathF.Max(_cfg.GetCVar(NFCCVars.MinPOIDistance), 0f);
        var planets = WgPlanetSpots(map);

        for (var step = 0; step <= WgMaxSwing * 2; step++)
        {
            // 0, 1, -1, 2, -2 and so on.
            var swing = (step + 1) / 2 * (step % 2 == 0 ? -1 : 1);
            var spot = (across + Angle.FromDegrees(swing)).ToVec() * distance;
            if (_stationCoords.All(station => Vector2.Distance(station, spot) >= clearance)
                && planets.All(planet => Vector2.Distance(planet, spot) >= WgPlanetClearance))
                return spot;
        }

        Log.Warning($"No clear spot for {proto.ID} within {WgMaxSwing} degrees of opposite; placing it straight across.");
        return across.ToVec() * distance;
    }

    /// <summary>Where a point of interest stands on a map, or null if it isn't there.</summary>
    private Vector2? WgPlacedAt(MapId map, ProtoId<PointOfInterestPrototype> id)
    {
        // The sector map is still paused while round start fills it.
        var query = AllEntityQuery<WGTradeStationComponent, TransformComponent>();
        while (query.MoveNext(out _, out var station, out var xform))
        {
            if (station.Id == id.Id && xform.MapID == map)
                return _wgTransform.GetWorldPosition(xform);
        }

        return null;
    }

    /// <summary>
    /// Where a map's planets are. Points of interest are placed before the star system rule starts, so a map with no
    /// system yet goes by the rules added to the round.
    /// </summary>
    private List<Vector2> WgPlanetSpots(MapId map)
    {
        var systems = new HashSet<ProtoId<StarSystemPrototype>>();
        if (_wgMaps.TryGetMap(map, out var mapUid) && TryComp<StarSystemMapComponent>(mapUid, out var stars) && stars.System is { } built)
        {
            systems.Add(built);
        }
        else
        {
            var rules = AllEntityQuery<StarSystemRuleComponent>();
            while (rules.MoveNext(out var rule))
            {
                systems.Add(rule.System);
            }
        }

        return systems.SelectMany(system => _proto.Index(system).Planets)
            .Select(planet => new Vector2(MathF.Cos(planet.Angle), MathF.Sin(planet.Angle)) * planet.Distance)
            .ToList();
    }

    /// <summary>Replaces the entities on a freshly loaded grid that its point of interest swaps for others.</summary>
    private void WgSwapEntities(EntityUid grid, PointOfInterestPrototype proto)
    {
        if (proto.Swaps.Count == 0)
            return;

        var found = new List<(EntityUid Old, EntProtoId New)>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (Prototype(child)?.ID is { } id && proto.Swaps.TryGetValue(id, out var swap))
                found.Add((child, swap));
        }

        foreach (var (old, swap) in found)
        {
            var xform = Transform(old);
            SpawnAttachedTo(swap, xform.Coordinates, rotation: xform.LocalRotation);
            Del(old);
        }
    }
}
