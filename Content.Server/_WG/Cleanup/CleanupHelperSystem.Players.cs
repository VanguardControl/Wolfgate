using System.Numerics;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Cleanup;

/// <summary>Player protection from a position snapshot taken once a tick, instead of a spatial lookup per candidate.</summary>
public sealed partial class CleanupHelperSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private List<MapCoordinates> _wgPlayers = new();
    private GameTick _wgPlayersTick = GameTick.Zero;

    /// <summary>Where every connected player's entity is, ghosts too, and every vehicle with a player in its cabin.</summary>
    private readonly List<MapCoordinates> _wgWitnesses = new();
    private GameTick _wgWitnessesTick = GameTick.Zero;

    private EntityQuery<MindContainerComponent> _wgContainerQuery;
    private EntityQuery<TransformComponent> _wgXformQuery;

    /// <summary>Distance to the nearest player-bound entity on the same map, or infinity if there is none.</summary>
    public float WGNearestPlayerDistance(EntityCoordinates coord)
    {
        var mapPos = _transform.ToMapCoordinates(coord, logError: false);
        if (mapPos.MapId == MapId.Nullspace)
            return float.PositiveInfinity;

        WGRefreshPlayers();

        var bestSquared = float.PositiveInfinity;
        foreach (var player in _wgPlayers)
        {
            if (player.MapId != mapPos.MapId)
                continue;

            var squared = Vector2.DistanceSquared(player.Position, mapPos.Position);
            if (squared < bestSquared)
                bestSquared = squared;
        }

        return MathF.Sqrt(bestSquared);
    }

    /// <summary>
    /// Whether anybody is within range of a spot to see what happens there: a body with a mind, a ghost, or someone in a
    /// vehicle. A range that is no positive number counts as somebody, so that it never lets anything be deleted.
    /// </summary>
    public bool WGIsAnyoneNear(EntityCoordinates coord, float range)
    {
        if (!float.IsFinite(range) || range <= 0f || WGNearestPlayerDistance(coord) <= range)
            return true;

        WGRefreshWitnesses();
        var spot = _transform.ToMapCoordinates(coord, logError: false);
        foreach (var witness in _wgWitnesses)
        {
            if (witness.MapId == spot.MapId && Vector2.DistanceSquared(witness.Position, spot.Position) <= range * range)
                return true;
        }

        return false;
    }

    private void WGRefreshWitnesses()
    {
        var now = _timing.CurTick;
        if (now == _wgWitnessesTick)
            return;

        _wgWitnessesTick = now;
        _wgWitnesses.Clear();
        var query = AllEntityQuery<ActorComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            // Someone in a vehicle's cabin is where the vehicle is.
            if (TryComp<VehicleInteriorOccupantComponent>(uid, out var occupant) && Exists(occupant.Vehicle))
                uid = occupant.Vehicle;

            var at = _transform.GetMapCoordinates(uid);
            if (at.MapId != MapId.Nullspace)
                _wgWitnesses.Add(at);
        }
    }

    /// <summary>
    /// Rebuilds the snapshot on the first check of a tick, with the same player test the lookup used. Nobody moves
    /// within a tick, so every check sees players where they are now.
    /// </summary>
    private void WGRefreshPlayers()
    {
        var now = _timing.CurTick;
        if (now == _wgPlayersTick)
            return;

        _wgPlayersTick = now;
        _wgPlayers.Clear();

        // Walks the minds, a few hundred, to the bodies they own, not every mob's empty mind container. A mind's
        // owned entity and that entity's container point at each other, so this finds the same bodies. All, not just
        // unpaused: the lookup this replaced found paused players too.
        var query = AllEntityQuery<MindComponent>();
        while (query.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is not { } body
                || _ghostQuery.HasComp(body)
                || !_wgContainerQuery.TryComp(body, out var container)
                || !container.HasMind
                || !_wgXformQuery.TryComp(body, out var xform))
                continue;

            var pos = _transform.GetMapCoordinates(body, xform);
            if (pos.MapId != MapId.Nullspace)
                _wgPlayers.Add(pos);
        }
    }
}
