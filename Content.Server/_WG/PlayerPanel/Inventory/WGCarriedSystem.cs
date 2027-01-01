using System.Globalization;
using System.Linq;
using Content.Server._WG.CyborgModules;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Silicons.Borgs;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel.Inventory;

/// <summary>
/// Reads and changes what a character carries, for the Player Panel's Inventory tab. It works from any distance and needs
/// no hands of the viewer, but asks the game's own rules whether a thing fits or comes off.
/// </summary>
public sealed partial class WGCarriedSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCyborgModuleSystem _modules = default!;

    /// <summary>How far from them the floor still counts as theirs, in metres.</summary>
    private const float FloorRange = 2f;

    /// <summary>How deep things are looked for inside each other.</summary>
    private const int MaxDepth = 16;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _outfits.Clear());
    }

    /// <summary>Whether a body has anything to do with the tab.</summary>
    public bool Carries(EntityUid body)
    {
        return HasComp<InventoryComponent>(body) || HasComp<HandsComponent>(body) || HasComp<BorgChassisComponent>(body);
    }

    /// <summary>Where a thing is, and the container it is in; none on the floor.</summary>
    private readonly record struct Found(WGCarriedPlace Place, BaseContainer? Container);

    /// <summary>
    /// Where something is, if the character carries it at any depth or it lies beside them. Null for anything else, such as
    /// an organ, or a thing that has been taken away since the window showed it.
    /// </summary>
    private Found? Find(EntityUid body, EntityUid item)
    {
        if (TerminatingOrDeleted(item) || item == body || !IsThing(item))
            return null;

        if (!_containers.TryGetContainingContainer((item, null, null), out var container))
            return LiesBeside(body, item) ? new Found(new WGCarriedPlace(WGCarriedKind.Floor), null) : null;

        var top = container;
        for (var depth = 0; top.Owner != body; depth++)
        {
            if (depth > MaxDepth)
                return null;

            if (_containers.TryGetContainingContainer((top.Owner, null, null), out var next))
            {
                top = next;
                continue;
            }

            // In a bag on the floor.
            return IsThing(top.Owner) && LiesBeside(body, top.Owner) ? Inside(container) : null;
        }

        if (PlaceOnBody(body, top) is not { } place)
            return null;

        return top == container ? new Found(place, container) : Inside(container);
    }

    private Found Inside(BaseContainer container)
    {
        return new Found(new WGCarriedPlace(WGCarriedKind.Inside, container.ID, GetNetEntity(container.Owner)), container);
    }

    /// <summary>What a container of the body itself is; null for one that is no place to carry things, such as an organ's.</summary>
    private WGCarriedPlace? PlaceOnBody(EntityUid body, BaseContainer container)
    {
        if (TryComp<BorgChassisComponent>(body, out var chassis))
        {
            if (container == chassis.ModuleContainer)
                return new WGCarriedPlace(WGCarriedKind.Module);

            if (container == chassis.BrainContainer)
                return new WGCarriedPlace(WGCarriedKind.Brain);

            if (CellSlot(body)?.ContainerSlot == container)
                return new WGCarriedPlace(WGCarriedKind.Cell);
        }

        if (TryComp<HandsComponent>(body, out var hands) && _hands.TryGetHand(body, container.ID, out _, hands))
            return new WGCarriedPlace(WGCarriedKind.Hand, container.ID);

        if (TryComp<ImplantedComponent>(body, out var implanted) && container == implanted.ImplantContainer)
            return new WGCarriedPlace(WGCarriedKind.Implant);

        return _inventory.HasSlot(body, container.ID) ? new WGCarriedPlace(WGCarriedKind.Slot, container.ID) : null;
    }

    private ItemSlot? CellSlot(EntityUid body)
    {
        return TryComp<PowerCellSlotComponent>(body, out var cell) && _itemSlots.TryGetSlot(body, cell.CellSlotId, out var slot) ? slot : null;
    }

    private bool LiesBeside(EntityUid body, EntityUid item)
    {
        var at = Transform(body);
        var there = Transform(item);
        return !there.Anchored
               && there.MapID == at.MapID
               && !_containers.IsEntityOrParentInContainer(body)
               && !_containers.IsEntityOrParentInContainer(item)
               && (_transform.GetWorldPosition(there) - _transform.GetWorldPosition(at)).LengthSquared() <= FloorRange * FloorRange;
    }

    /// <summary>
    /// Whether something is a thing a person could hold: not a solution, an action or a status effect, which are entities in
    /// a container as well, nor the placeholder that keeps a second hand busy. The bag staff put things in counts too.
    /// </summary>
    private bool IsThing(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid) && !HasComp<VirtualItemComponent>(uid) || Prototype(uid)?.ID == Bag.Id;
    }

    /// <summary>The things directly in another.</summary>
    private IEnumerable<EntityUid> Contents(EntityUid holder)
    {
        if (!TryComp<ContainerManagerComponent>(holder, out var manager))
            yield break;

        foreach (var container in manager.Containers.Values)
        {
            foreach (var item in container.ContainedEntities)
            {
                if (IsThing(item))
                    yield return item;
            }
        }
    }

    /// <summary>
    /// Why something can't be taken from where it is, in words; null when it can.
    /// </summary>
    /// <param name="never">It can't be forced either, because it would break what it belongs to.</param>
    private string? WhyHeld(EntityUid body, EntityUid item, Found from, out bool never)
    {
        never = false;
        if (TryComp<AttachedClothingComponent>(item, out var attached) && Exists(attached.AttachedUid))
        {
            never = true;
            return Loc.GetString("wg-player-panel-inventory-held-attached", ("item", Name(attached.AttachedUid)));
        }

        switch (from.Place.Kind)
        {
            case WGCarriedKind.Implant:
                never = true;
                return Loc.GetString("wg-player-panel-inventory-held-implant");
            case WGCarriedKind.Brain:
                never = true;
                return Loc.GetString("wg-player-panel-inventory-held-brain");
            case WGCarriedKind.Hand when HasComp<BorgChassisComponent>(body) && HasComp<UnremoveableComponent>(item):
                never = true;
                return Loc.GetString("wg-player-panel-inventory-held-module");
            case WGCarriedKind.Slot:
                if (_inventory.WGStaffCanUnequip(body, item, from.Place.Id, out var reason))
                    return null;

                // The game's general refusal speaks to the wearer.
                return Loc.GetString(reason == "inventory-component-can-unequip-cannot" ? "wg-player-panel-inventory-held" : reason);
            case WGCarriedKind.Floor:
                return null;
            default:
                return from.Container == null || _containers.CanRemove(item, from.Container)
                    ? null
                    : Loc.GetString("wg-player-panel-inventory-held");
        }
    }

    /// <summary>Whether a player is in something, or in anything inside it, however deep.</summary>
    private bool HoldsSomebody(EntityUid uid)
    {
        var open = new Stack<EntityUid>();
        open.Push(uid);
        while (open.TryPop(out var next))
        {
            if (HasComp<ActorComponent>(next) || TryComp<MindContainerComponent>(next, out var mind) && mind.HasMind)
                return true;

            if (!TryComp<ContainerManagerComponent>(next, out var manager))
                continue;

            foreach (var inside in manager.Containers.Values.SelectMany(container => container.ContainedEntities))
            {
                open.Push(inside);
            }
        }

        return false;
    }

    /// <summary>A place in words, for a sentence and for the log.</summary>
    private string Words(EntityUid body, WGCarriedPlace place)
    {
        switch (place.Kind)
        {
            case WGCarriedKind.Slot:
                return _inventory.TryGetSlot(body, place.Id, out var slot) ? SlotName(slot) : place.Id;
            case WGCarriedKind.Hand:
                return TryComp<HandsComponent>(body, out var hands) && _hands.TryGetHand(body, place.Id, out var hand, hands) ? HandName(hand) : place.Id;
            case WGCarriedKind.Inside:
                return TryGetEntity(place.Holder, out var holder) ? Name(holder.Value) : string.Empty;
            default:
                return Loc.GetString($"wg-player-panel-inventory-place-{place.Kind.ToString().ToLowerInvariant()}");
        }
    }

    /// <summary>The template's own names are in English and only half in words.</summary>
    private string SlotName(SlotDefinition slot)
    {
        return Loc.TryGetString($"wg-player-panel-inventory-slot-{slot.Name.ToLowerInvariant()}", out var name)
            ? name
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slot.DisplayName.Replace('_', ' '));
    }

    private string HandName(Hand hand)
    {
        return Loc.GetString($"wg-player-panel-inventory-hand-{hand.Location.ToString().ToLowerInvariant()}");
    }
}
