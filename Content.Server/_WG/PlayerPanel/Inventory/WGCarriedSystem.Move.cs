using System.Linq;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel.Inventory;

public sealed partial class WGCarriedSystem
{
    /// <summary>
    /// Puts something they carry, or that lies beside them, somewhere else on them or on the floor. What is worn or held
    /// where it goes changes places with it.
    /// </summary>
    public WGPlayerPanelResult Move(EntityUid body, NetEntity thing, WGCarriedPlace to)
    {
        if (!TryGetEntity(thing, out var found) || Find(body, found.Value) is not { } from)
            return Refuse("wg-player-panel-inventory-gone");

        var item = found.Value;
        var name = Name(item);
        if (from.Place == to || from.Place.Kind == WGCarriedKind.Inside && to.Kind == WGCarriedKind.Inside && from.Place.Holder == to.Holder)
            return Refuse("wg-player-panel-inventory-there", ("item", name));

        if (WhyHeld(body, item, from, out _) is { } held)
            return Refuse("wg-player-panel-inventory-stuck", ("item", name), ("reason", held));

        if (WhyNot(body, item, to, out var other) is { } why)
            return WGPlayerPanelResult.Fail(why);

        Found there = default;
        if (other is { } occupant)
        {
            if (Find(body, occupant) is not { } place)
                return Refuse("wg-player-panel-inventory-gone");

            there = place;
            if (WhyHeld(body, occupant, there, out _) is { } stays)
                return Refuse("wg-player-panel-inventory-stuck", ("item", Name(occupant)), ("reason", stays));
        }

        var where = $"{Named(item)} from {Words(body, from.Place)} to {Words(body, to)}";
        var hung = Detach(body, item, from);
        if (other is { } removed)
            hung.AddRange(Detach(body, removed, there));

        if (!Put(body, item, to))
        {
            // Something the rules asked before didn't say. Everything goes back.
            PutBack(body, item, from);
            if (other is { } kept)
                PutBack(body, kept, there);

            Rehang(body, hung);
            return Refuse("wg-player-panel-inventory-refused", ("item", name), ("place", Words(body, to)));
        }

        if (other is not { } swapped)
        {
            return Done(Rehang(body, hung), Loc.GetString("wg-player-panel-inventory-moved", ("item", name), ("place", Words(body, to))), where);
        }

        // What was there goes where the other came from, if it fits.
        var back = from.Place.Kind != WGCarriedKind.Floor && WhyNot(body, swapped, from.Place, out var taken) == null && taken == null && Put(body, swapped, from.Place);
        if (!back)
            Drop(body, swapped);

        return Done(Rehang(body, hung),
            Loc.GetString(back ? "wg-player-panel-inventory-swapped" : "wg-player-panel-inventory-replaced", ("item", name), ("other", Name(swapped))),
            $"{where}, in place of {Named(swapped)}, which went to {(back ? Words(body, from.Place) : "the floor")}");
    }

    /// <summary>Takes something off although the game says it doesn't come off, and puts it on the floor.</summary>
    public WGPlayerPanelResult ForceOff(EntityUid body, NetEntity thing)
    {
        if (!TryGetEntity(thing, out var found) || Find(body, found.Value) is not { } from || from.Container == null)
            return Refuse("wg-player-panel-inventory-gone");

        var item = found.Value;
        var name = Name(item);
        var held = WhyHeld(body, item, from, out var never);
        if (never)
            return Refuse("wg-player-panel-inventory-stuck", ("item", name), ("reason", held ?? string.Empty));

        var log = $"{Named(item)} forced off from {Words(body, from.Place)}";
        var hung = Detach(body, item, from);
        // Some things are gone once they leave a body.
        if (!TerminatingOrDeleted(item))
        {
            if (from.Container.Contains(item))
                return Refuse("wg-player-panel-inventory-stuck", ("item", name), ("reason", held ?? Loc.GetString("wg-player-panel-inventory-held")));

            Drop(body, item);
        }

        return Done(Rehang(body, hung), Loc.GetString("wg-player-panel-inventory-forced", ("item", name)), log);
    }

    /// <summary>Hands something to the viewer: into a free hand, or beside their ghost.</summary>
    public WGPlayerPanelResult Take(ICommonSession viewer, EntityUid body, NetEntity thing)
    {
        if (viewer.AttachedEntity is not { } taker || TerminatingOrDeleted(taker))
            return Refuse("wg-player-panel-result-no-body");

        if (!TryGetEntity(thing, out var found) || Find(body, found.Value) is not { } from)
            return Refuse("wg-player-panel-inventory-gone");

        var item = found.Value;
        var name = Name(item);
        if (WhyHeld(body, item, from, out _) is { } held)
            return Refuse("wg-player-panel-inventory-stuck", ("item", name), ("reason", held));

        var log = $"{Named(item)} from {Words(body, from.Place)} to {ToPrettyString(taker)}";
        var hung = Detach(body, item, from);
        // Both hands for what needs both, or it lies beside them.
        var hand = (!TryComp<HandsComponent>(taker, out var hands) || !TryComp<MultiHandedItemComponent>(item, out var big) || hands.CountFreeHands() >= big.HandsNeeded)
                   && _hands.TryPickupAnyHand(taker, item, checkActionBlocker: false, animate: false);
        if (!hand)
            _transform.DropNextTo(item, taker);

        return Done(Rehang(body, hung), Loc.GetString(hand ? "wg-player-panel-inventory-taken" : "wg-player-panel-inventory-taken-beside", ("item", name)), log);
    }

    /// <summary>Makes a new thing and puts it in a place. What is worn or held there goes to the floor.</summary>
    public WGPlayerPanelResult Give(EntityUid body, string id, WGCarriedPlace to)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) || !WGCarriedRules.CanGive(prototype, EntityManager.ComponentFactory))
            return Refuse("wg-player-panel-inventory-no-item");

        // The rules look at the thing itself, so it has to be there to ask them.
        var item = SpawnNextToOrDrop(id, body);
        if (TerminatingOrDeleted(item))
            return Refuse("wg-player-panel-inventory-no-item");

        var name = Name(item);
        if (WhyNot(body, item, to, out var other) is { } why)
        {
            Del(item);
            return WGPlayerPanelResult.Fail(why);
        }

        var log = $"gave {Named(item)} to {Words(body, to)}";
        var hung = new List<(string Slot, EntityUid Item)>();
        Found there = default;
        if (other is { } occupant)
        {
            var place = Find(body, occupant);
            var stays = place is { } known ? WhyHeld(body, occupant, known, out _) : Loc.GetString("wg-player-panel-inventory-held");
            if (place is not { } worn || stays != null)
            {
                Del(item);
                return Refuse("wg-player-panel-inventory-stuck", ("item", Name(occupant)), ("reason", stays ?? string.Empty));
            }

            there = worn;
            hung = Detach(body, occupant, there);
            Drop(body, occupant);
            log += $", in place of {Named(occupant)}, which went to the floor";
        }

        if (!Put(body, item, to))
        {
            Del(item);
            if (other is { } kept)
                PutBack(body, kept, there);

            Rehang(body, hung);
            return Refuse("wg-player-panel-inventory-refused", ("item", name), ("place", Words(body, to)));
        }

        var text = other is { } replaced
            ? Loc.GetString("wg-player-panel-inventory-replaced", ("item", name), ("other", Name(replaced)))
            : Loc.GetString("wg-player-panel-inventory-given", ("item", name), ("place", Words(body, to)));
        return Done(Rehang(body, hung), text, log);
    }

    /// <summary>Deletes something with everything in it, unless a player is in there.</summary>
    public WGPlayerPanelResult Delete(EntityUid body, NetEntity thing)
    {
        if (!TryGetEntity(thing, out var found) || Find(body, found.Value) is not { } from)
            return Refuse("wg-player-panel-inventory-gone");

        var item = found.Value;
        var name = Name(item);
        var held = WhyHeld(body, item, from, out var never);
        if (never)
            return Refuse("wg-player-panel-inventory-stuck", ("item", name), ("reason", held ?? string.Empty));

        if (HoldsSomebody(item))
            return Refuse("wg-player-panel-inventory-somebody", ("item", name));

        var log = $"deleted {Named(item)} with {Contents(item).Count()} things in it, from {Words(body, from.Place)}";
        // Taken off first, so what hangs on it isn't left in slots that need it.
        var hung = Detach(body, item, from);
        Del(item);
        return Done(Rehang(body, hung), Loc.GetString("wg-player-panel-inventory-deleted", ("item", name)), log);
    }

    /// <summary>Fills a cyborg's power cell.</summary>
    public WGPlayerPanelResult Charge(EntityUid body)
    {
        if (CellSlot(body)?.Item is not { } cell || !TryComp<BatteryComponent>(cell, out var battery))
            return Refuse("wg-player-panel-inventory-no-cell");

        var old = battery.CurrentCharge;
        _battery.SetCharge(cell, battery.MaxCharge, battery);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-inventory-charged"), $"charge of {ToPrettyString(cell)} from {old:0} to {battery.CurrentCharge:0}");
    }

    #region Rules

    /// <summary>
    /// Why something can't go to a place, in words; null when it can.
    /// </summary>
    /// <param name="other">What is in the place now and would have to make room.</param>
    private string? WhyNot(EntityUid body, EntityUid item, WGCarriedPlace to, out EntityUid? other)
    {
        other = null;
        var name = Name(item);
        switch (to.Kind)
        {
            case WGCarriedKind.Floor:
                return null;
            case WGCarriedKind.Slot:
                if (!_inventory.TryGetSlotContainer(body, to.Id, out var slot, out var definition))
                    return Loc.GetString("wg-player-panel-inventory-no-place");

                other = slot.ContainedEntity;
                if (definition.DependsOn is { } under && !_inventory.TryGetSlotEntity(body, under, out _))
                    return Loc.GetString("wg-player-panel-inventory-why-hangs", ("item", name), ("place", Words(body, new WGCarriedPlace(WGCarriedKind.Slot, under))));

                if (_inventory.WGStaffCanEquip(body, item, to.Id, out var reason))
                    return null;

                return reason switch
                {
                    "inventory-component-can-equip-does-not-fit" => Loc.GetString("wg-player-panel-inventory-why-fit", ("item", name), ("place", SlotName(definition))),
                    "inventory-component-can-equip-cannot" => Loc.GetString("wg-player-panel-inventory-why-wear", ("item", name), ("place", SlotName(definition))),
                    _ => Loc.GetString("wg-player-panel-inventory-why-said", ("item", name), ("reason", Loc.GetString(reason))),
                };
            case WGCarriedKind.Hand:
                return WhyNotHeld(body, item, name, to, out other);
            case WGCarriedKind.Inside:
                return WhyNotInside(body, item, name, to);
            case WGCarriedKind.Module:
                if (!TryComp<BorgChassisComponent>(body, out var chassis))
                    return Loc.GetString("wg-player-panel-inventory-no-place");

                if (!HasComp<BorgModuleComponent>(item))
                    return Loc.GetString("wg-player-panel-inventory-why-module", ("item", name));

                if (chassis.ModuleCount >= chassis.MaxModules)
                    return Loc.GetString("wg-player-panel-inventory-why-modules-full", ("max", chassis.MaxModules));

                return _borg.CanInsertModule(body, item, chassis) ? null : Loc.GetString("wg-player-panel-inventory-why-module-refused", ("item", name));
            case WGCarriedKind.Cell:
                if (!HasComp<BorgChassisComponent>(body) || CellSlot(body) is not { ContainerSlot: { } container } cell)
                    return Loc.GetString("wg-player-panel-inventory-no-place");

                other = container.ContainedEntity;
                // The slot's own check wants the panel open, which staff don't need.
                return _whitelist.IsWhitelistFail(cell.Whitelist, item) || _whitelist.IsBlacklistPass(cell.Blacklist, item) || !_containers.CanInsert(item, container, assumeEmpty: true)
                    ? Loc.GetString("wg-player-panel-inventory-why-fit", ("item", name), ("place", Words(body, to)))
                    : null;
            default:
                return Loc.GetString("wg-player-panel-inventory-no-place");
        }
    }

    private string? WhyNotHeld(EntityUid body, EntityUid item, string name, WGCarriedPlace to, out EntityUid? other)
    {
        other = null;
        if (!TryComp<HandsComponent>(body, out var hands) || !_hands.TryGetHand(body, to.Id, out var hand, hands) || hand.Container is not { } container)
            return Loc.GetString("wg-player-panel-inventory-no-place");

        other = container.ContainedEntity;
        if (HasComp<VirtualItemComponent>(other))
            return Loc.GetString("wg-player-panel-inventory-why-busy", ("place", HandName(hand)));

        if (!_containers.CanInsert(item, container, assumeEmpty: true))
            return Loc.GetString("wg-player-panel-inventory-why-fit", ("item", name), ("place", HandName(hand)));

        if (!TryComp<MultiHandedItemComponent>(item, out var big))
            return null;

        // Its own hands, and that of what makes room, are free by then.
        var free = hands.Hands.Values.Count(held => held.HeldEntity is not { } what
                                                    || what == item
                                                    || held == hand
                                                    || CompOrNull<VirtualItemComponent>(what)?.BlockingEntity is { } blocks
                                                    && (blocks == item || blocks == hand.HeldEntity));
        return free >= big.HandsNeeded ? null : Loc.GetString("wg-player-panel-inventory-why-hands", ("item", name), ("count", big.HandsNeeded));
    }

    private string? WhyNotInside(EntityUid body, EntityUid item, string name, WGCarriedPlace to)
    {
        if (!TryGetEntity(to.Holder, out var found) || Find(body, found.Value) == null && !IsImplant(body, found.Value))
            return Loc.GetString("wg-player-panel-inventory-gone");

        var holder = found.Value;
        for (var outer = holder; outer.IsValid(); outer = Transform(outer).ParentUid)
        {
            if (outer == item)
                return Loc.GetString("wg-player-panel-inventory-why-itself", ("item", name));
        }

        if (TryComp<ItemSlotsComponent>(holder, out var slots) && _itemSlots.TryGetAvailableSlot((holder, slots), item, null, out _, emptyOnly: true))
            return null;

        string? reason = null;
        if (TryComp<StorageComponent>(holder, out var storage) && _storage.CanInsert(holder, item, out reason, storage))
            return null;

        return reason == null
            ? Loc.GetString("wg-player-panel-inventory-why-inside", ("item", name), ("holder", Name(holder)))
            : Loc.GetString("wg-player-panel-inventory-why-inside-said", ("item", name), ("holder", Name(holder)), ("reason", Loc.GetString(reason)));
    }

    #endregion

    #region Moving

    /// <summary>
    /// Takes something out of where it is; nobody is asked any more. It ends up loose beside them.
    /// </summary>
    /// <returns>What hung on it and fell off with it, such as an ID on a jumpsuit, and from which slot.</returns>
    private List<(string Slot, EntityUid Item)> Detach(EntityUid body, EntityUid item, Found from)
    {
        var hung = new List<(string Slot, EntityUid Item)>();
        switch (from.Place.Kind)
        {
            case WGCarriedKind.Floor:
                return hung;
            case WGCarriedKind.Slot:
                AddHanging(body, from.Place.Id, hung);
                _inventory.TryUnequip(body, body, from.Place.Id, silent: true, force: true);
                break;
            case WGCarriedKind.Hand when TryComp<HandsComponent>(body, out var hands) && _hands.TryGetHand(body, from.Place.Id, out var hand, hands):
                _hands.TryDrop(body, hand, checkActionBlocker: false, doDropInteraction: false, handsComp: hands);
                FreeHands(item, hands);
                break;
            case WGCarriedKind.Module:
                // Staff took it, so the character goes on owning it.
                _modules.TakenByStaff(item);
                break;
        }

        if (from.Container is { } container && !TerminatingOrDeleted(item) && container.Contains(item))
            _containers.Remove(item, container, force: true);

        return hung;
    }

    /// <summary>
    /// Frees the other hands something big was held with. What blocks them would only be gone at the end of the tick, and
    /// something else may need them now.
    /// </summary>
    private void FreeHands(EntityUid item, HandsComponent hands)
    {
        foreach (var hand in hands.Hands.Values)
        {
            if (hand.Container is { ContainedEntity: { } held } container && CompOrNull<VirtualItemComponent>(held)?.BlockingEntity == item)
                _containers.Remove(held, container, force: true);
        }
    }

    private void AddHanging(EntityUid body, string slot, List<(string Slot, EntityUid Item)> hung)
    {
        if (!_inventory.TryGetSlots(body, out var slots))
            return;

        foreach (var other in slots)
        {
            if (other.DependsOn != slot)
                continue;

            if (_inventory.TryGetSlotEntity(body, other.Name, out var item))
                hung.Add((other.Name, item.Value));

            AddHanging(body, other.Name, hung);
        }
    }

    /// <summary>Hangs back what fell off with something, where there is something to hang it on again.</summary>
    /// <returns>How many stay on the floor.</returns>
    private int Rehang(EntityUid body, List<(string Slot, EntityUid Item)> hung)
    {
        var left = 0;
        foreach (var (slot, item) in hung)
        {
            // Gone, or put away by whatever it belongs to.
            if (TerminatingOrDeleted(item) || _containers.IsEntityInContainer(item))
                continue;

            if (WhyNot(body, item, new WGCarriedPlace(WGCarriedKind.Slot, slot), out var other) != null || other != null
                || !_inventory.TryEquip(body, body, item, slot, silent: true, force: true))
                left++;
        }

        return left;
    }

    /// <summary>Puts something loose in a place that <see cref="WhyNot"/> agreed to.</summary>
    private bool Put(EntityUid body, EntityUid item, WGCarriedPlace to)
    {
        if (TerminatingOrDeleted(item))
            return false;

        switch (to.Kind)
        {
            case WGCarriedKind.Floor:
                Drop(body, item);
                return true;
            case WGCarriedKind.Slot:
                return _inventory.TryEquip(body, body, item, to.Id, silent: true, force: true);
            case WGCarriedKind.Hand:
                return _hands.TryPickup(body, item, to.Id, checkActionBlocker: false, animate: false);
            case WGCarriedKind.Module when TryComp<BorgChassisComponent>(body, out var chassis):
                _borg.InsertModule((body, chassis), item);
                return _containers.TryGetContainingContainer((item, null, null), out var bay) && bay.Owner == body;
            case WGCarriedKind.Cell when CellSlot(body)?.ContainerSlot is { } cell:
                return _containers.Insert(item, cell);
            case WGCarriedKind.Inside when TryGetEntity(to.Holder, out var holder):
                if (_itemSlots.TryInsertEmpty(holder.Value, item, null))
                    return true;

                if (!HasComp<StorageComponent>(holder) || !_storage.Insert(holder.Value, item, out _, playSound: false))
                    return false;

                // Part of a stack may have gone onto another, with no room for the rest.
                if (!TerminatingOrDeleted(item) && !_containers.IsEntityInContainer(item))
                    Drop(body, item);

                return true;
            default:
                return false;
        }
    }

    private void PutBack(EntityUid body, EntityUid item, Found from)
    {
        if (TerminatingOrDeleted(item))
            return;

        if (from.Place.Kind == WGCarriedKind.Floor || from.Container is not { } container || !_containers.Insert(item, container, force: true))
            Drop(body, item);
    }

    /// <summary>At their feet, or in what they are in themselves.</summary>
    private void Drop(EntityUid body, EntityUid item)
    {
        if (!TerminatingOrDeleted(item))
            _transform.DropNextTo(item, body);
    }

    #endregion

    /// <summary>A thing for the admin log, with how many.</summary>
    private string Named(EntityUid item)
    {
        var amount = CompOrNull<Content.Shared.Stacks.StackComponent>(item)?.Count ?? 1;
        return amount > 1 ? $"{ToPrettyString(item)} x{amount}" : ToPrettyString(item).ToString();
    }

    private WGPlayerPanelResult Refuse(string text, params (string, object)[] args)
    {
        return WGPlayerPanelResult.Fail(Loc.GetString(text, args));
    }

    /// <param name="fell">How many things hung on what was moved and are on the floor now.</param>
    private WGPlayerPanelResult Done(int fell, string text, string log)
    {
        return fell == 0
            ? WGPlayerPanelResult.Ok(text, log)
            : WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-inventory-fell", ("text", text), ("count", fell)), $"{log}; {fell} things that hung on it fell off");
    }
}
