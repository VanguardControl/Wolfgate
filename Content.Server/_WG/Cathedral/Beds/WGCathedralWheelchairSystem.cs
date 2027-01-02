using System.Linq;
using Content.Server._WG.Cathedral.Laws;
using Content.Shared._WG.RaceArachnid.SpareLegs;
using Content.Shared.Body.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Foldable;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Traits.Assorted;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Beds;

/// <summary>Whoever can't walk has a wheelchair with them wherever the Shard puts them.</summary>
public sealed partial class WGCathedralWheelchairSystem : EntitySystem
{
    /// <summary>Tiles from somebody who can't walk within which a wheelchair with nobody in it is theirs.</summary>
    private const float Near = 3f;

    private static readonly EntProtoId Another = "VehicleWheelchair";
    private static readonly Vector2i[] Ways = { new(0, -1), new(1, 0), new(-1, 0), new(0, 1) };

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FoldableSystem _folding = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;

    /// <summary>Whether somebody can't walk: their legs don't move, or none of them is left.</summary>
    public bool Needs(EntityUid mob)
    {
        return HasComp<LegsParalyzedComponent>(mob)
            || TryComp<BodyComponent>(mob, out var body) && body.RequiredLegs > 0 && body.LegEntities.Count == 0 && !HasComp<WGOnSpareLegsComponent>(mob);
    }

    /// <summary>Whether something is a wheelchair, folded or not.</summary>
    public bool IsWheelchair(EntityUid uid) => HasComp<VehicleComponent>(uid) && HasComp<FoldableComponent>(uid);

    /// <summary>The wheelchair somebody sits in or, if they can't walk, the nearest to them that nobody has.</summary>
    public EntityUid? Of(EntityUid mob)
    {
        if (CompOrNull<BuckleComponent>(mob)?.BuckledTo is { } seat && IsWheelchair(seat))
            return seat;

        if (!Needs(mob))
            return null;

        var at = _transform.GetMapCoordinates(mob);
        return _lookup.GetEntitiesInRange<VehicleComponent>(at, Near, LookupFlags.Uncontained)
            .Where(one => one.Comp.Rider == null && IsWheelchair(one))
            .OrderBy(one => (_transform.GetWorldPosition(one) - at.Position).LengthSquared())
            .Select(one => (EntityUid?) one.Owner).FirstOrDefault();
    }

    /// <summary>
    /// Puts somebody somewhere else, in their wheelchair if they sit in it. Whoever can't walk finds one beside them: their own, or another if somebody
    /// has that or would see it go.
    /// </summary>
    public void Put(EntityUid mob, EntityCoordinates to, EntityUid? theirs = null)
    {
        theirs ??= Of(mob);
        if (theirs is { } seat && CompOrNull<BuckleComponent>(mob)?.BuckledTo == seat)
        {
            Move(seat, to);
            return;
        }

        var ground = Transform(mob).GridUid;
        _transform.SetCoordinates(mob, to);
        if (!Needs(mob))
            return;

        if (theirs is { } chair && !TerminatingOrDeleted(chair) && ground != null && Transform(chair).ParentUid == ground
            && CompOrNull<VehicleComponent>(chair)?.Rider == null && !_eyes.On(chair))
            Move(chair, Beside(to));
        else
            SpawnAttachedTo(Another, Beside(to));
    }

    private void Move(EntityUid chair, EntityCoordinates to)
    {
        if (TryComp<PullableComponent>(chair, out var pulled) && pulled.BeingPulled)
            _pulling.TryStopPull(chair, pulled);
        if (TryComp<FoldableComponent>(chair, out var folds) && folds.IsFolded)
            _folding.SetFolded(chair, folds, false);
        _transform.SetCoordinates(chair, to);
    }

    /// <summary>A clear tile next to a place, and not in a door. The place itself if there is none.</summary>
    private EntityCoordinates Beside(EntityCoordinates to)
    {
        if (!TryComp<MapGridComponent>(to.EntityId, out var grid))
            return to;

        var tile = _maps.LocalToTile(to.EntityId, grid, to);
        foreach (var way in Ways)
        {
            if (!_turf.IsTileBlocked(to.EntityId, tile + way, CollisionGroup.MobMask, grid)
                && !_maps.GetAnchoredEntities(to.EntityId, grid, tile + way).Any(HasComp<DoorComponent>))
                return _maps.GridTileToLocal(to.EntityId, grid, tile + way);
        }

        return to;
    }
}
