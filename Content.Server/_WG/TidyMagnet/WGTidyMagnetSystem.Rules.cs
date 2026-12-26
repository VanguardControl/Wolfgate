using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Explosion.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.LandMines;
using Content.Server.Nuke;
using Content.Server.Nutrition.Components;
using Content.Server.Objectives.Components.Targets;
using Content.Server._NF.Shipyard.Components;
using Content.Server._WG.Companies;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Whitelist.Components;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Access.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Cargo.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Contraband;
using Content.Shared.Conveyor;
using Content.Shared.Explosion.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Materials;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Nuke;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Placeable;
using Content.Shared.Radio.Components;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TidyMagnet;

/// <summary>What a tidy magnet may take: where it lies, what it is, and who is near it.</summary>
public sealed partial class WGTidyMagnetSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private SpaceCleanupSystem _cleanup = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    /// <summary>How deep into an item's containers the checks look, such as a mouse in a bag in a duffel bag.</summary>
    private const int MaxDepth = 5;

    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _bodies = new();
    private readonly List<MapCoordinates> _people = new();

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<PullableComponent> _pullableQuery;

    private void InitializeRules()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _pullableQuery = GetEntityQuery<PullableComponent>();
    }

    /// <summary>The radius that takes in the whole area, in metres.</summary>
    private static float AreaRange(WGTidyMagnetSettings settings)
    {
        if (!settings.Rectangle)
            return settings.Reach;

        var width = Math.Max(settings.West, settings.East) + 1f;
        var height = Math.Max(settings.South, settings.North) + 1f;
        return MathF.Sqrt(width * width + height * height);
    }

    /// <summary>
    /// Whether an item lies loose in the magnet's area: on the floor of its own grid, or outside its ship. Gives the
    /// place it lies in, in the grid's coordinates.
    /// </summary>
    private bool InArea(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, EntityUid item, out Vector2 position)
    {
        position = default;
        var (_, magnet, xform) = ent;
        var itemXform = Transform(item);
        if (itemXform.Anchored || itemXform.MapID != xform.MapID ||
            !_physicsQuery.TryComp(item, out var physics) || physics.BodyStatus != BodyStatus.OnGround ||
            physics.BodyType == BodyType.Static ||
            _pullableQuery.TryComp(item, out var pullable) && pullable.BeingPulled ||
            HasComp<ThrownItemComponent>(item) || HasComp<JointComponent>(item))
            return false;

        var onGrid = itemXform.ParentUid == grid.Owner;
        if (!onGrid && (hull == null || itemXform.ParentUid != xform.MapUid))
            return false;

        position = onGrid
            ? itemXform.LocalPosition
            : _map.WorldToLocal(grid, grid.Comp, _transform.GetWorldPosition(itemXform));

        var tile = position.Floored();
        if (magnet.Settings.Rectangle && hull == null)
        {
            var offset = tile - _map.LocalToTile(grid, grid.Comp, xform.Coordinates);
            if (offset.X < -magnet.Settings.West || offset.X > magnet.Settings.East ||
                offset.Y < -magnet.Settings.South || offset.Y > magnet.Settings.North)
                return false;
        }
        else if (Vector2.DistanceSquared(position, xform.LocalPosition) > magnet.Settings.Reach * magnet.Settings.Reach)
        {
            return false;
        }

        // What is on the target already is where it belongs.
        if (onGrid && tile == target.Tile)
            return false;

        return hull == null ? OnBareFloor(grid, tile) : IsOutside(hull, grid, item, onGrid, tile, position);
    }

    /// <summary>Whether a tile is floor to drop things on: no table, rack, conveyor or cargo pallet stands there.</summary>
    private bool OnBareFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<PlaceableSurfaceComponent>(uid) || HasComp<ConveyorComponent>(uid) || HasComp<CargoPalletComponent>(uid))
                return false;
        }

        return true;
    }

    /// <summary>Whether the magnet is set to take this item, and nothing about the item or its target forbids it.</summary>
    private bool CanTake(WGTidyMagnetComponent magnet, EntityUid item, TidyTarget target)
    {
        // Held by an ore magnet or another tidy magnet.
        if (HasComp<WGOreMagnetPulledComponent>(item) && !magnet.Pulling.ContainsKey(item))
            return false;

        if ((magnet.Settings.Kinds & KindOf(item)) == 0 || _whitelist.IsBlacklistPass(magnet.Blacklist, item) ||
            HasComp<UnremoveableComponent>(item) || IsProtected(item, 0))
            return false;

        return target.Kind != TidyTargetKind.Disposal || MayDispose(magnet, item);
    }

    /// <summary>The first kind that fits an item, from the plainest sign to the vaguest.</summary>
    public WGTidyKinds KindOf(EntityUid item)
    {
        if (_tag.HasTag(item, TrashTag))
            return WGTidyKinds.Trash;
        if (HasComp<GunComponent>(item) || HasComp<AmmoComponent>(item) || HasComp<CartridgeAmmoComponent>(item) ||
            HasComp<BallisticAmmoProviderComponent>(item))
            return WGTidyKinds.Weapons;
        if (HasComp<ClothingComponent>(item))
            return WGTidyKinds.Clothing;
        if (HasComp<ToolComponent>(item))
            return WGTidyKinds.Tools;
        if (HasComp<FoodComponent>(item) || HasComp<DrinkComponent>(item))
            return WGTidyKinds.Food;
        if (HasComp<PaperComponent>(item))
            return WGTidyKinds.Papers;
        return HasComp<MaterialComponent>(item) ? WGTidyKinds.Materials : WGTidyKinds.Other;
    }

    /// <summary>
    /// Whether an item, or anything inside it, is one no tidy magnet moves: somebody or a part of them, something a
    /// player can take over, a live explosive, or an objective.
    /// </summary>
    private bool IsProtected(EntityUid uid, int depth)
    {
        if (HasComp<MobStateComponent>(uid) || HasComp<BodyComponent>(uid) || HasComp<BodyPartComponent>(uid) ||
            HasComp<OrganComponent>(uid) || HasComp<ActorComponent>(uid) ||
            TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind ||
            HasComp<GhostRoleComponent>(uid) || HasComp<GhostTakeoverAvailableComponent>(uid) ||
            HasComp<ToggleableGhostRoleComponent>(uid) ||
            HasComp<ActiveTimerTriggerComponent>(uid) || HasComp<LandMineComponent>(uid) ||
            HasComp<TriggerOnProximityComponent>(uid) ||
            HasComp<NukeComponent>(uid) || HasComp<NukeDiskComponent>(uid) || HasComp<StealTargetComponent>(uid))
            return true;

        // Too deep to be sure of, so it stays.
        if (depth >= MaxDepth)
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var containers))
            return false;

        foreach (var container in _container.GetAllContainers(uid, containers))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (IsProtected(contained, depth + 1))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether an item may go down a disposal unit: no identity, money, deed or voucher, nothing a faction or company
    /// owns or a player bought, nothing with something in it, and nothing dear.
    /// </summary>
    private bool MayDispose(WGTidyMagnetComponent magnet, EntityUid item)
    {
        if (HasComp<IdCardComponent>(item) || HasComp<PdaComponent>(item) || HasComp<ShuttleDeedComponent>(item) ||
            HasComp<CashComponent>(item) || HasComp<ShipyardVoucherComponent>(item) ||
            HasComp<NFShipyardVoucherComponent>(item) || HasComp<EncryptionKeyComponent>(item) ||
            HasComp<ContrabandComponent>(item) || HasComp<WGCompanyPropertyComponent>(item) ||
            HasComp<VendingMachinePurchaseComponent>(item) || HasComp<WGTradeOriginComponent>(item) ||
            _cleanup.WGKept(item))
            return false;

        if (TryComp<ContainerManagerComponent>(item, out var containers))
        {
            foreach (var container in _container.GetAllContainers(item, containers))
            {
                if (container.ContainedEntities.Count > 0)
                    return false;
            }
        }

        return _pricing.GetPrice(item) <= magnet.DisposalMaxPrice;
    }

    /// <summary>
    /// Lists the people in range: anyone a player is in, and every body with a face, so the belongings of the dead and
    /// of the disconnected are left beside them. For a ship's magnet, only the ones outside.
    /// </summary>
    private void GatherPeople(MapCoordinates origin, float range, WGHullTidyMagnetComponent? hull, Entity<MapGridComponent> grid)
    {
        _people.Clear();
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != origin.MapId || HasComp<GhostComponent>(uid))
                continue;

            var position = _transform.GetMapCoordinates(uid, xform);
            if ((position.Position - origin.Position).LengthSquared() <= range * range && !IsAboard(hull, grid, uid))
                _people.Add(position);
        }

        _bodies.Clear();
        _lookup.GetEntitiesInRange(origin, range, _bodies, LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var (uid, _) in _bodies)
        {
            if (!IsAboard(hull, grid, uid))
                _people.Add(_transform.GetMapCoordinates(uid));
        }
    }

    /// <summary>Whether one of the people last gathered is within range of an item.</summary>
    private bool NearPeople(EntityUid item, float range)
    {
        var position = _transform.GetMapCoordinates(item).Position;
        foreach (var person in _people)
        {
            if ((person.Position - position).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }
}
