using System.Linq;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Server._WG.PlayerPanel.Inventory;

public sealed partial class WGCarriedSystem
{
    /// <summary>The most things a search looks at.</summary>
    private const int MaxSearched = 5000;

    /// <summary>
    /// What the tab shows of a body: the slots and hands with what is in them, and the contents of what the viewer has
    /// opened. The rest is only counted.
    /// </summary>
    public WGCarriedData Read(NetUserId user, EntityUid body, WGCarriedLook? look)
    {
        var data = new WGCarriedData();
        AddSpots(body, data);
        if (TryComp<ImplantedComponent>(body, out var implanted))
        {
            foreach (var implant in implanted.ImplantContainer.ContainedEntities)
            {
                data.Implants.Add(Describe(implant, Loc.GetString("wg-player-panel-inventory-held-implant"), true));
            }
        }

        if (_outfits.TryGetValue(user, out var outfit))
            data.Outfit = new WGCarriedOutfit(outfit.By, outfit.At, outfit.Worn.Count);

        if (look != null)
            AddOpened(body, look, data);

        return data;
    }

    private void AddSpots(EntityUid body, WGCarriedData data)
    {
        if (_inventory.TryGetSlots(body, out var slots))
        {
            foreach (var slot in slots)
            {
                if (!_inventory.TryGetSlotContainer(body, slot.Name, out var container, out _))
                    continue;

                data.Spots.Add(Spot(body, new WGCarriedPlace(WGCarriedKind.Slot, slot.Name), SlotName(slot), container,
                    slot.TextureName, slot.StrippingWindowPos, slot.SlotFlags));
            }
        }

        if (TryComp<HandsComponent>(body, out var hands))
        {
            // As they are on screen, not the active one first.
            foreach (var name in hands.SortedHands)
            {
                if (_hands.TryGetHand(body, name, out var hand, hands))
                    data.Spots.Add(Spot(body, new WGCarriedPlace(WGCarriedKind.Hand, name), HandName(hand), hand.Container));
            }
        }

        if (!TryComp<BorgChassisComponent>(body, out var chassis))
            return;

        data.Cyborg = true;
        data.MaxModules = chassis.MaxModules;
        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            data.Spots.Add(Spot(body, new WGCarriedPlace(WGCarriedKind.Module), Words(body, new WGCarriedPlace(WGCarriedKind.Module)), chassis.ModuleContainer, item: module));
        }

        if (CellSlot(body) is { ContainerSlot: { } cellSlot })
        {
            data.Spots.Add(Spot(body, new WGCarriedPlace(WGCarriedKind.Cell), Words(body, new WGCarriedPlace(WGCarriedKind.Cell)), cellSlot));
            if (TryComp<BatteryComponent>(cellSlot.ContainedEntity, out var battery) && battery.MaxCharge > 0)
                data.Charge = (int) MathF.Round(100 * battery.CurrentCharge / battery.MaxCharge);
        }

        data.Spots.Add(Spot(body, new WGCarriedPlace(WGCarriedKind.Brain), Words(body, new WGCarriedPlace(WGCarriedKind.Brain)), chassis.BrainContainer));
    }

    /// <summary>
    /// What a picture of somebody is drawn from: the body with all its parts, and what it wears and holds, but nothing that
    /// is in those.
    /// </summary>
    public void AddPictured(EntityUid body, HashSet<EntityUid> pictured)
    {
        pictured.Add(body);
        var open = new Stack<EntityUid>();
        open.Push(body);
        while (open.TryPop(out var uid))
        {
            if (!TryComp<ContainerManagerComponent>(uid, out var manager))
                continue;

            foreach (var container in manager.Containers.Values)
            {
                var carried = uid == body && PlaceOnBody(body, container) != null;
                foreach (var inside in container.ContainedEntities)
                {
                    if (pictured.Add(inside) && !carried)
                        open.Push(inside);
                }
            }
        }
    }

    /// <param name="item">What is in it, for a container with room for several.</param>
    private WGCarriedSpot Spot(EntityUid body, WGCarriedPlace place, string name, BaseContainer? container,
        string texture = "", Vector2i cell = default, SlotFlags fits = SlotFlags.NONE, EntityUid? item = null)
    {
        item ??= (container as ContainerSlot)?.ContainedEntity;
        if (item is not { } inside)
            return new WGCarriedSpot(place, name, texture, cell, fits, null);

        // A second hand on something big, or one that pulls somebody.
        if (TryComp<VirtualItemComponent>(inside, out var busy))
        {
            var with = Exists(busy.BlockingEntity) ? Name(busy.BlockingEntity) : string.Empty;
            return new WGCarriedSpot(place, name, texture, cell, fits,
                new WGCarriedItem(GetNetEntity(inside), with, string.Empty, 1, 0, false, Loc.GetString("wg-player-panel-inventory-held-busy", ("item", with)), true));
        }

        var why = WhyHeld(body, inside, new Found(place, container), out var never);
        return new WGCarriedSpot(place, name, texture, cell, fits, Describe(inside, why, never));
    }

    private WGCarriedItem Describe(EntityUid uid, string? held = null, bool never = false)
    {
        var meta = MetaData(uid);
        var prototype = meta.EntityPrototype;
        return new WGCarriedItem(
            GetNetEntity(uid),
            prototype != null && prototype.Name == meta.EntityName ? null : meta.EntityName,
            prototype?.ID ?? string.Empty,
            CompOrNull<StackComponent>(uid)?.Count ?? 1,
            Contents(uid).Count(),
            HasComp<StorageComponent>(uid) || HasComp<ItemSlotsComponent>(uid),
            held,
            never);
    }

    /// <summary>One inside another. Only what can't be told from the thing itself is left to the moment it is moved.</summary>
    private WGCarriedItem DescribeInside(EntityUid body, EntityUid uid, BaseContainer container)
    {
        var why = WhyHeld(body, uid, Inside(container), out var never);
        return Describe(uid, why, never);
    }

    private void AddOpened(EntityUid body, WGCarriedLook look, WGCarriedData data)
    {
        var search = (look.Search ?? string.Empty).Trim();
        if (search.Length > WGCarriedLook.MaxSearch)
            search = search.Substring(0, WGCarriedLook.MaxSearch);

        // The hits stand where the bags would.
        if (search.Length > 0)
        {
            data.Search = search;
            Search(body, search, data);
            return;
        }

        foreach (var opened in (look.Open ?? new List<WGCarriedOpened>()).Take(WGCarriedLook.MaxOpen))
        {
            if (opened == null || !TryGetEntity(opened.Holder, out var holder) || data.Open.Any(branch => branch.Holder == opened.Holder)
                || Find(body, holder.Value) == null && !IsImplant(body, holder.Value))
                continue;

            var items = new List<WGCarriedItem>();
            var total = 0;
            var rows = Math.Clamp(opened.Rows, 1, WGCarriedLook.MaxRows);
            foreach (var item in Contents(holder.Value))
            {
                if (total++ < rows && _containers.TryGetContainingContainer((item, null, null), out var container))
                    items.Add(DescribeInside(body, item, container));
            }

            data.Open.Add(new WGCarriedBranch(opened.Holder, items, total));
        }

        if (look.Floor <= 0)
            return;

        var around = Transform(body).Coordinates;
        var lying = _lookup.GetEntitiesInRange<ItemComponent>(around, FloorRange, LookupFlags.Uncontained).Select(found => found.Owner)
            .Concat(_lookup.GetEntitiesInRange<StorageComponent>(around, FloorRange, LookupFlags.Uncontained).Select(found => found.Owner))
            .Distinct()
            .Where(found => Find(body, found) is { Place.Kind: WGCarriedKind.Floor })
            .OrderBy(found => Name(found), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(found => found.Id)
            .ToList();
        data.Floor = new WGCarriedBranch(default,
            lying.Take(Math.Min(look.Floor, WGCarriedLook.MaxRows)).Select(found => Describe(found)).ToList(),
            lying.Count);
    }

    private bool IsImplant(EntityUid body, EntityUid uid)
    {
        return TryComp<ImplantedComponent>(body, out var implanted) && implanted.ImplantContainer.Contains(uid);
    }

    /// <summary>Finds things by name or prototype in everything they carry, with the way to each.</summary>
    private void Search(EntityUid body, string search, WGCarriedData data)
    {
        // Each with the names of what it is in.
        var open = new Queue<(EntityUid Uid, string Path, string Inside, Found At, int Depth)>();
        foreach (var spot in data.Spots)
        {
            if (spot.Item != null && TryGetEntity(spot.Item.Uid, out var worn) && _containers.TryGetContainingContainer((worn.Value, null, null), out var container))
                open.Enqueue((worn.Value, spot.Name, string.Empty, new Found(spot.Place, container), 0));
        }

        foreach (var implant in data.Implants)
        {
            if (TryGetEntity(implant.Uid, out var uid) && _containers.TryGetContainingContainer((uid.Value, null, null), out var container))
                open.Enqueue((uid.Value, Loc.GetString("wg-player-panel-inventory-place-implant"), string.Empty, new Found(new WGCarriedPlace(WGCarriedKind.Implant), container), 0));
        }

        for (var looked = 0; looked < MaxSearched && open.TryDequeue(out var next); looked++)
        {
            var (uid, path, inside, at, depth) = next;
            var name = Name(uid);
            if (!HasComp<VirtualItemComponent>(uid)
                && (name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || (Prototype(uid)?.ID.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)))
            {
                data.HitsTotal++;
                if (data.Hits.Count < WGCarriedLook.MaxHits)
                    data.Hits.Add(new WGCarriedHit(Describe(uid, WhyHeld(body, uid, at, out var never), never), path));
            }

            if (depth >= MaxDepth)
                continue;

            var within = inside.Length == 0 ? name : Loc.GetString("wg-player-panel-inventory-path", ("outer", inside), ("inner", name));
            foreach (var item in Contents(uid))
            {
                if (_containers.TryGetContainingContainer((item, null, null), out var container))
                    open.Enqueue((item, within, within, Inside(container), depth + 1));
            }
        }
    }
}
