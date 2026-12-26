using System.Numerics;
using Content.Server.Disposal.Unit;
using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Database;
using Content.Shared.Disposal.Components;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Content.Shared.Storage;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.TidyMagnet;

/// <summary>Where a tidy magnet brings things: finding the target, its room, and putting an item there.</summary>
public sealed partial class WGTidyMagnetSystem
{
    [Dependency] private DisposalUnitSystem _disposal = default!;
    [Dependency] private EntityStorageSystem _entityStorage = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>Items waiting in a disposal unit at which it counts as full, such as one that has no power to flush.</summary>
    private const int DisposalLimit = 30;

    /// <summary>How far from the middle of its tile an item is set down, in metres.</summary>
    private const float PileSpread = 0.2f;

    private readonly HashSet<Entity<ItemComponent>> _pile = new();

    /// <summary>
    /// Finds the target and checks it can take anything at all. Returns what is wrong with it, or null. Without a link
    /// the target is the floor in front of the machine.
    /// </summary>
    private WGTidyMagnetStatus? CheckTarget(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid,
        out TidyTarget target)
    {
        var magnet = ent.Comp1;
        if (!FindTarget(ent, grid, out target))
            return WGTidyMagnetStatus.TargetGone;

        if (target.Uid is { } uid && target.Kind is TidyTargetKind.Crate or TidyTargetKind.Storage &&
            TryComp<LockComponent>(uid, out var locked) && _lock.IsLocked((uid, locked)))
            return WGTidyMagnetStatus.TargetLocked;

        if (target.Kind == TidyTargetKind.Floor &&
            (!_map.TryGetTileRef(grid, grid.Comp, target.Tile, out var floor) || floor.Tile.IsEmpty ||
             _turf.IsTileBlocked(floor, CollisionGroup.Impassable)))
            return WGTidyMagnetStatus.TargetGone;

        return IsFull(magnet, target) ? WGTidyMagnetStatus.TargetFull : null;
    }

    /// <summary>Finds the target. A linked one that was destroyed, picked up or taken off the grid is lost for good.</summary>
    private bool FindTarget(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid,
        out TidyTarget target)
    {
        target = default;
        var (_, magnet, xform) = ent;
        if (magnet.Target is { } uid)
        {
            if (TerminatingOrDeleted(uid) || !TryComp(uid, out TransformComponent? targetXform) ||
                targetXform.ParentUid != grid.Owner || KindOfTarget(uid) is not { } kind ||
                (targetXform.LocalPosition - xform.LocalPosition).Length() > magnet.TargetRange)
            {
                magnet.Target = null;
                magnet.TargetLost = true;
                return false;
            }

            // A crate standing open holds nothing, so things are piled on its tile as they would be on a rack.
            if (kind == TidyTargetKind.Crate && CompOrNull<EntityStorageComponent>(uid)?.Open == true)
                kind = TidyTargetKind.Surface;

            target = new TidyTarget(kind, uid, targetXform.LocalPosition.Floored(), targetXform.Coordinates);
            return true;
        }

        if (magnet.TargetLost)
            return false;

        var tile = magnet.TargetTile ??
                   _map.LocalToTile(grid, grid.Comp, xform.Coordinates) + Front(xform);
        target = new TidyTarget(TidyTargetKind.Floor, null, tile, _map.GridTileToLocal(grid, grid.Comp, tile));
        return true;
    }

    /// <summary>The tile the machine faces, from its own.</summary>
    private static Vector2i Front(TransformComponent xform)
    {
        var facing = xform.LocalRotation.RotateVec(-Vector2.UnitY);
        return new Vector2i((int) MathF.Round(facing.X), (int) MathF.Round(facing.Y));
    }

    private TidyTargetKind? KindOfTarget(EntityUid uid)
    {
        if (HasComp<DisposalUnitComponent>(uid))
            return TidyTargetKind.Disposal;
        if (HasComp<EntityStorageComponent>(uid))
            return TidyTargetKind.Crate;
        if (HasComp<StorageComponent>(uid))
            return TidyTargetKind.Storage;
        return HasComp<PlaceableSurfaceComponent>(uid) ? TidyTargetKind.Surface : null;
    }

    /// <summary>Whether the target has no room for anything more, counting what is on its way.</summary>
    private bool IsFull(WGTidyMagnetComponent magnet, TidyTarget target)
    {
        switch (target.Kind)
        {
            case TidyTargetKind.Disposal:
                return Comp<DisposalUnitComponent>(target.Uid!.Value).Container.ContainedEntities.Count >= DisposalLimit;
            case TidyTargetKind.Crate:
                var crate = Comp<EntityStorageComponent>(target.Uid!.Value);
                return crate.Contents.ContainedEntities.Count >= crate.Capacity;
            case TidyTargetKind.Storage:
                var storage = Comp<StorageComponent>(target.Uid!.Value);
                return _storage.GetCumulativeItemAreas((target.Uid.Value, storage)) >= storage.Grid.GetArea();
            default:
                return PileCount(target) >= magnet.Settings.PileLimit;
        }
    }

    /// <summary>Items lying on the target's tile.</summary>
    private int PileCount(TidyTarget target)
    {
        _pile.Clear();
        _lookup.GetEntitiesInRange(_transform.ToMapCoordinates(target.Coordinates), 1f, _pile,
            LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        var count = 0;
        foreach (var (item, _) in _pile)
        {
            var xform = Transform(item);
            if (xform.ParentUid == target.Coordinates.EntityId && !xform.Anchored && xform.LocalPosition.Floored() == target.Tile)
                count++;
        }

        return count;
    }

    /// <summary>Whether the target can take this item now, with the ones already on their way.</summary>
    private TidyRoom RoomFor(WGTidyMagnetComponent magnet, TidyTarget target, EntityUid item)
    {
        var coming = magnet.Pulling.Count;
        switch (target.Kind)
        {
            case TidyTargetKind.Disposal:
                var unit = Comp<DisposalUnitComponent>(target.Uid!.Value);
                if (unit.Container.ContainedEntities.Count + coming >= DisposalLimit)
                    return TidyRoom.Full;
                return _disposal.CanInsert(target.Uid.Value, unit, item) ? TidyRoom.Fits : TidyRoom.Refused;

            case TidyTargetKind.Crate:
                var crate = Comp<EntityStorageComponent>(target.Uid!.Value);
                if (crate.Contents.ContainedEntities.Count + coming >= crate.Capacity)
                    return TidyRoom.Full;
                return _entityStorage.CanInsert(item, target.Uid.Value, crate) ? TidyRoom.Fits : TidyRoom.Refused;

            case TidyTargetKind.Storage:
                var storage = Comp<StorageComponent>(target.Uid!.Value);
                if (!_storage.CanInsert(target.Uid.Value, item, out _, storage, ignoreLocation: true))
                    return TidyRoom.Refused;
                return _storage.TryGetAvailableGridSpace((target.Uid.Value, storage), item, out _)
                    ? TidyRoom.Fits
                    : TidyRoom.Full;

            default:
                return PileCount(target) + coming >= magnet.Settings.PileLimit ? TidyRoom.Full : TidyRoom.Fits;
        }
    }

    /// <summary>Moves an item to the target in one step and shows it flying there.</summary>
    private void Deliver(Entity<WGTidyMagnetComponent, TransformComponent> ent, TidyTarget target, EntityUid item)
    {
        var xform = Transform(item);
        var grid = target.Coordinates.EntityId;
        var from = _transform.ToCoordinates(grid, _transform.GetMapCoordinates(item, xform));
        var rotation = xform.LocalRotation;
        var name = ToPrettyString(item);
        var place = target.Uid is { } uid ? ToPrettyString(uid).ToString() : target.Coordinates.ToString();

        switch (target.Kind)
        {
            case TidyTargetKind.Disposal:
                var unit = Comp<DisposalUnitComponent>(target.Uid!.Value);
                if (!_container.Insert(item, unit.Container))
                    return;
                _disposal.AfterInsert(target.Uid.Value, unit, item);
                break;

            case TidyTargetKind.Crate:
                if (!_entityStorage.Insert(item, target.Uid!.Value))
                    return;
                break;

            case TidyTargetKind.Storage:
                if (!_storage.Insert(target.Uid!.Value, item, out _, playSound: false))
                    return;
                break;

            default:
                var spot = target.Coordinates.Offset(_random.NextVector2Box(PileSpread, PileSpread));
                _transform.SetCoordinates((item, xform, MetaData(item)), spot, Angle.Zero);
                _physics.SetLinearVelocity(item, Vector2.Zero);
                _physics.SetAngularVelocity(item, 0f);
                break;
        }

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):magnet} moved {name} to {place}");
        // A stack that joined another is gone, and there is nothing left to show.
        if (!TerminatingOrDeleted(item))
            _storage.PlayPickupAnimation(item, from, target.Coordinates, rotation);
    }

    private enum TidyTargetKind : byte
    {
        Floor,
        Surface,
        Disposal,
        Crate,
        Storage,
    }

    private enum TidyRoom : byte
    {
        Fits,
        Full,
        /// <summary>The target never takes this item, however empty it is.</summary>
        Refused,
    }

    /// <summary>A target found for one walk.</summary>
    private readonly record struct TidyTarget(TidyTargetKind Kind, EntityUid? Uid, Vector2i Tile, EntityCoordinates Coordinates);
}
