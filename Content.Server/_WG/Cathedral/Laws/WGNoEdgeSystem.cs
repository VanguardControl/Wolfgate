using System.Numerics;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Wraps the world: walking off one edge comes in at the opposite one, with vehicle and pulled things. Ships are left to the bounds.</summary>
public sealed partial class WGNoEdgeSystem : EntitySystem
{
    /// <summary>Tiles short of the world's radius where someone goes over, and where they come in.</summary>
    public const float Over = 8f, In = 11f;

    /// <summary>The most things in one line behind somebody.</summary>
    private const int Line = 8;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.25);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = WGCathedralTurns.Next(_timing.CurTime, Every);
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } walker || HasComp<GhostComponent>(walker))
                continue;

            TryCross(_world.Outside(walker));
        }
    }

    /// <summary>Takes someone over to the far side if they have walked out far enough; false if they haven't.</summary>
    public bool TryCross(EntityUid walker)
    {
        if (Transform(walker).MapUid is not { } map || !TryComp<WGCathedralLayerComponent>(map, out var layer) || !layer.Ground
            || !TryGetOutermost(walker, map, out var first))
            return false;

        var at = _transform.GetWorldPosition(first);
        var distance = (at - layer.Centre).Length();
        if (distance <= layer.Radius - Over)
            return false;

        var by = Clear(map, layer.Centre, (layer.Centre - at) * ((layer.Radius - In) / distance)) - at;
        foreach (var whole in Together(walker, map))
        {
            Shift(whole, by);
        }

        return true;
    }

    /// <summary>Moves what stands on the ground. A vehicle counts for itself where it is, and stops dead if it finds itself elsewhere.</summary>
    public void Shift(EntityUid whole, Vector2 by)
    {
        _transform.SetWorldPosition(whole, _transform.GetWorldPosition(whole) + by);
        if (!TryComp<GridVehicleMoverComponent>(whole, out var mover))
            return;

        mover.Position += by;
        mover.TargetPosition += by;
        mover.CurrentTile = mover.Position.Floored();
        Dirty(whole, mover);
    }

    /// <summary>Everything on the ground that has to be moved with somebody: what they ride, whoever pulls them, and what any of those pull.</summary>
    public List<EntityUid> Together(EntityUid walker, EntityUid map)
    {
        var line = new List<EntityUid>();
        Join(walker);
        for (var i = 0; i < line.Count && line.Count < Line; i++)
        {
            Follow(line[i]);
            // Whoever drives, or is carried, may pull something as well.
            var riders = Transform(line[i]).ChildEnumerator;
            while (riders.MoveNext(out var rider))
            {
                Follow(rider);
            }
        }

        return line;

        void Join(EntityUid? uid)
        {
            if (uid is { } one && TryGetOutermost(one, map, out var whole) && !line.Contains(whole))
                line.Add(whole);
        }

        void Follow(EntityUid uid)
        {
            Join(CompOrNull<PullableComponent>(uid)?.Puller);
            Join(CompOrNull<PullerComponent>(uid)?.Pulling);
        }
    }

    /// <summary>What stands on the ground and carries something: itself, its chair or its vehicle. False in a hull.</summary>
    public bool TryGetOutermost(EntityUid uid, EntityUid map, out EntityUid outermost)
    {
        outermost = uid;
        if (Transform(uid).MapUid != map)
            return false;

        while (Transform(outermost).ParentUid is { Valid: true } parent && parent != map)
        {
            outermost = parent;
        }

        return outermost != map && !HasComp<MapGridComponent>(outermost) && !Transform(outermost).Anchored;
    }

    /// <summary>The nearest place to a point of the rim where somebody can stand, looking along the rim both ways.</summary>
    private Vector2 Clear(EntityUid map, Vector2 centre, Vector2 at)
    {
        if (!TryComp<MapGridComponent>(map, out var grid))
            return centre + at;

        var tile = 1f / at.Length();
        for (var step = 0; step < 24; step++)
        {
            var turn = new Angle((step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * tile);
            var spot = centre + turn.RotateVec(at);
            var under = _maps.GetTileRef(map, grid, new EntityCoordinates(map, spot));
            if (!under.Tile.IsEmpty && !_turf.IsTileBlocked(under, CollisionGroup.MobMask))
                return spot;
        }

        return centre + at;
    }
}
