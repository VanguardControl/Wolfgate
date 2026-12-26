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
using Content.Server.Power.Components;
using Content.Server._NF.Shipyard.Components;
using Content.Server._WG.Companies;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Whitelist.Components;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.TidyMagnet;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Access.Components;
using Content.Shared.Atmos.Components;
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
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle.Components;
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
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Tiles;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Melee;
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
    private static readonly ProtoId<TagPrototype> SurgeryToolTag = "SurgeryTool";

    /// <summary>Tool qualities that make an item a tool to people.</summary>
    private static readonly string[] WorkQualities =
    {
        "Anchoring", "Applicating", "Axing", "Cutting", "Digging", "Hammering", "Prying", "Pulsing", "Sawing", "Screwing",
        "Welding",
    };

    /// <summary>Slots things are carried in rather than worn.</summary>
    private const SlotFlags CarrySlots = SlotFlags.BACK | SlotFlags.BELT | SlotFlags.SUITSTORAGE | SlotFlags.POCKET |
                                         SlotFlags.IDCARD | SlotFlags.WALLET;

    /// <summary>Damage of a hit from which something that is no tool counts as a weapon.</summary>
    private const int WeaponDamage = 12;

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
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<PlaceableSurfaceComponent>(uid) || HasComp<ConveyorComponent>(uid) || HasComp<CargoPalletComponent>(uid))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the magnet is set to take this item, and nothing about the item or its target forbids it. An item of two
    /// kinds is only taken if both are on.
    /// </summary>
    private bool CanTake(WGTidyMagnetComponent magnet, EntityUid item, TidyTarget target)
    {
        // Held by an ore magnet or another tidy magnet.
        if (HasComp<WGOreMagnetPulledComponent>(item) && !magnet.Pulling.ContainsKey(item))
            return false;

        if ((KindsOf(item) & ~magnet.Settings.Kinds) != 0 || _whitelist.IsBlacklistPass(magnet.Blacklist, item) ||
            HasComp<UnremoveableComponent>(item) || IsProtected(item, 0))
            return false;

        return target.Kind != TidyTargetKind.Disposal || MayDispose(magnet, item);
    }

    /// <summary>
    /// Every kind an item is, or <see cref="WGTidyKinds.Other"/> if it is none of them. Many components sit on things
    /// their name doesn't suit: moths can eat cloth and paper, cash and meat are materials, a rifle can be worn and a
    /// full bottle rolls dough. Each check leaves those out, so that a kind is what its label in the window says.
    /// </summary>
    public WGTidyKinds KindsOf(EntityUid item)
    {
        var kinds = WGTidyKinds.None;
        if (_tag.HasTag(item, TrashTag))
            kinds |= WGTidyKinds.Trash;

        var paper = HasComp<PaperComponent>(item);
        if (paper)
            kinds |= WGTidyKinds.Papers;

        var food = HasComp<DrinkComponent>(item) ||
                   !paper && TryComp<FoodComponent>(item, out var edible) && !edible.RequiresSpecialDigestion;
        if (food)
            kinds |= WGTidyKinds.Food;

        var tool = IsWorkTool(item);
        if (tool)
            kinds |= WGTidyKinds.Tools;

        if (IsWeapon(item, food, tool))
            kinds |= WGTidyKinds.Weapons;

        if (IsClothing(item))
            kinds |= WGTidyKinds.Clothing;

        if (HasComp<FloorTileComponent>(item) || HasComp<CablePlacerComponent>(item) ||
            !food && HasComp<MaterialComponent>(item) && !HasComp<CashComponent>(item))
            kinds |= WGTidyKinds.Materials;

        return kinds == WGTidyKinds.None ? WGTidyKinds.Other : kinds;
    }

    /// <summary>Whether an item does a tool's or a surgeon's work. Slicing, rolling and honking alone don't count.</summary>
    private bool IsWorkTool(EntityUid item)
    {
        if (_tag.HasTag(item, SurgeryToolTag))
            return true;

        if (!TryComp<ToolComponent>(item, out var tool))
            return false;

        foreach (var quality in WorkQualities)
        {
            if (_tool.HasQuality(item, quality, tool))
                return true;
        }

        return false;
    }

    /// <summary>Whether an item is a gun, ammunition, a grenade, or hits hard and is made for little else.</summary>
    private bool IsWeapon(EntityUid item, bool food, bool tool)
    {
        if (HasComp<GunComponent>(item) || HasComp<CartridgeAmmoComponent>(item) ||
            HasComp<BallisticAmmoProviderComponent>(item) || HasComp<OnUseTimerTriggerComponent>(item) ||
            !food && HasComp<AmmoComponent>(item))
            return true;

        // A crowbar hurts, but it is a tool; so do toolboxes and gas tanks.
        if (tool || HasComp<StorageComponent>(item) || HasComp<GasTankComponent>(item))
            return false;

        return TryComp<MeleeWeaponComponent>(item, out var melee) && melee.Damage.GetTotal() >= WeaponDamage ||
               TryComp<ItemToggleMeleeWeaponComponent>(item, out var toggled) &&
               toggled.ActivatedDamage is { } hit && hit.GetTotal() >= WeaponDamage;
    }

    /// <summary>
    /// Whether an item is worn. What only goes on the back, belt or in a pocket counts if it is a bag or a suit, not if
    /// it is a gun, a gas tank or a PDA. Cigarettes don't count.
    /// </summary>
    private bool IsClothing(EntityUid item)
    {
        if (!TryComp<ClothingComponent>(item, out var clothing) || HasComp<SmokableComponent>(item))
            return false;

        return (clothing.Slots & ~CarrySlots) != SlotFlags.NONE || HasComp<ModSuitComponent>(item) ||
               HasComp<StorageComponent>(item) && !HasComp<GunComponent>(item);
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
