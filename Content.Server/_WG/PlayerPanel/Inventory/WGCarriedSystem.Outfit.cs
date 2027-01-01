using System.Linq;
using Content.Server.Administration.Commands;
using Content.Shared._WG.AdminTech;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel.Inventory;

public sealed partial class WGCarriedSystem
{
    /// <summary>What a player's own things go into when staff undress or dress them.</summary>
    public static readonly EntProtoId Bag = "WGClothesBag";

    /// <summary>The slot with the ID or PDA. A copy of one would be blank, so a saved outfit leaves it alone.</summary>
    private const string IdSlot = "id";

    /// <summary>What somebody wore when staff saved it. It is gone with the round.</summary>
    private sealed record SavedOutfit(string By, TimeSpan At, List<(string Slot, EntProtoId Prototype)> Worn);

    private readonly Dictionary<NetUserId, SavedOutfit> _outfits = new();

    /// <summary>Puts everything they wear and hold into a bag at their feet. What doesn't come off stays, and is named.</summary>
    public WGPlayerPanelResult Strip(EntityUid body)
    {
        var (count, kept) = Pack(body);
        if (count == 0)
        {
            return kept.Count == 0
                ? Refuse("wg-player-panel-inventory-strip-nothing")
                : Refuse("wg-player-panel-inventory-strip-stuck", ("items", Join(kept)));
        }

        return WGPlayerPanelResult.Ok(
            kept.Count == 0
                ? Loc.GetString("wg-player-panel-inventory-stripped", ("count", count))
                : Loc.GetString("wg-player-panel-inventory-stripped-some", ("count", count), ("items", Join(kept))),
            $"{count} things into a bag at their feet{(kept.Count > 0 ? $", still on: {Join(kept)}" : string.Empty)}");
    }

    /// <summary>Dresses them as an outfit. Their own things go into a bag at their feet first.</summary>
    public WGPlayerPanelResult Dress(EntityUid body, string gear)
    {
        if (!HasComp<InventoryComponent>(body) || !_prototypes.HasIndex<StartingGearPrototype>(gear))
            return Refuse("wg-player-panel-inventory-no-outfit");

        // The outfit would tear off what the game says stays on, so it isn't started.
        var stuck = Slots(body).Where(worn => worn.Held != null).Select(worn => Name(worn.Item)).ToList();
        if (stuck.Count > 0)
            return Refuse("wg-player-panel-inventory-dress-stuck", ("items", Join(stuck)));

        var (count, _) = Pack(body);
        var loose = new List<string>();
        SetOutfitCommand.SetOutfit(body, gear, EntityManager, (_, item) =>
        {
            if (!_containers.IsEntityInContainer(item))
                loose.Add(Name(item));
        });
        // The command puts everything on by force, also what this body can't wear.
        loose.AddRange(DropUnfit(body));

        return WGPlayerPanelResult.Ok(
            loose.Count == 0
                ? Loc.GetString("wg-player-panel-inventory-dressed", ("outfit", gear), ("count", count))
                : Loc.GetString("wg-player-panel-inventory-dressed-some", ("outfit", gear), ("count", count), ("items", Join(loose))),
            $"dressed as {gear}, {count} things of their own into a bag at their feet{(loose.Count > 0 ? $", on the floor: {Join(loose)}" : string.Empty)}");
    }

    /// <summary>
    /// Takes off the clothes of an outfit that this body can't wear, and what hangs on them. What was never made for its slot
    /// stays: many outfits have something a little too big in a pocket, and mean it.
    /// </summary>
    /// <returns>The names of what is on the floor now.</returns>
    private List<string> DropUnfit(EntityUid body)
    {
        var worn = Slots(body);
        foreach (var (slot, item, _) in worn.OrderBy(piece => DependsOnAnother(body, piece.Slot)))
        {
            if (!IsWorn(body, slot, item)
                || !_inventory.TryGetSlot(body, slot, out var definition)
                || !TryComp<ClothingComponent>(item, out var clothing) || (clothing.Slots & definition.SlotFlags) == 0
                || definition.DependsOn is { } under && !_inventory.TryGetSlotEntity(body, under, out _)
                || _inventory.WGStaffCanEquip(body, item, slot, out _))
                continue;

            _inventory.TryUnequip(body, body, slot, silent: true, force: true);
            Drop(body, item);
        }

        return worn.Where(piece => !IsWorn(body, piece.Slot, piece.Item)).Select(piece => Name(piece.Item)).ToList();
    }

    private bool IsWorn(EntityUid body, string slot, EntityUid item)
    {
        return _inventory.TryGetSlotEntity(body, slot, out var worn) && worn == item;
    }

    /// <summary>Remembers what they wear until the end of the shift. One outfit for each player, the last one saved.</summary>
    public WGPlayerPanelResult SaveOutfit(NetUserId user, EntityUid body, string by)
    {
        var worn = new List<(string Slot, EntProtoId Prototype)>();
        foreach (var (slot, item, _) in Slots(body))
        {
            if (slot != IdSlot
                && Prototype(item) is { } prototype
                && !HasComp<AttachedClothingComponent>(item)
                && !HasComp<UnremoveableComponent>(item)
                && !HasComp<WGAdminGearComponent>(item))
                worn.Add((slot, prototype.ID));
        }

        if (worn.Count == 0)
            return Refuse("wg-player-panel-inventory-save-nothing");

        _outfits[user] = new SavedOutfit(by, _ticker.RoundDuration(), worn);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-inventory-outfit-saved", ("count", worn.Count)),
            $"saved outfit: {Join(worn.Select(piece => $"{piece.Slot} {piece.Prototype}"))}");
    }

    /// <summary>
    /// Gives them new copies of the saved outfit. A slot that has the same thing keeps it, and what is in the way goes into a
    /// bag at their feet.
    /// </summary>
    public WGPlayerPanelResult WearOutfit(NetUserId user, EntityUid body)
    {
        if (!_outfits.TryGetValue(user, out var outfit))
            return Refuse("wg-player-panel-inventory-outfit-none");

        // A piece that comes off takes along what hangs on it, so the slots are looked at again for each.
        var missing = outfit.Worn
            .Where(piece => !_inventory.TryGetSlotEntity(body, piece.Slot, out var worn) || Prototype(worn.Value)?.ID != piece.Prototype.Id)
            .Select(piece => piece.Slot)
            .ToHashSet();
        if (missing.Count == 0)
            return Refuse("wg-player-panel-inventory-outfit-worn");

        var (packed, kept) = Pack(body, missing);
        var given = new List<string>();
        foreach (var (slot, prototype) in outfit.Worn.OrderBy(piece => DependsOnAnother(body, piece.Slot)))
        {
            if (_inventory.TryGetSlotEntity(body, slot, out _))
                continue;

            var item = SpawnNextToOrDrop(prototype, body);
            if (WhyNot(body, item, new WGCarriedPlace(WGCarriedKind.Slot, slot), out _) == null && _inventory.TryEquip(body, body, item, slot, silent: true, force: true))
            {
                given.Add($"{slot} {prototype}");
                continue;
            }

            kept.Add(Name(item));
            Del(item);
        }

        return WGPlayerPanelResult.Ok(
            kept.Count == 0
                ? Loc.GetString("wg-player-panel-inventory-outfit-given", ("count", given.Count), ("packed", packed))
                : Loc.GetString("wg-player-panel-inventory-outfit-given-some", ("count", given.Count), ("packed", packed), ("items", Join(kept))),
            $"saved outfit worn again, given: {Join(given)}; {packed} things into a bag at their feet{(kept.Count > 0 ? $"; not changed: {Join(kept)}" : string.Empty)}");
    }

    /// <summary>
    /// Puts what they wear, and what they hold unless only some slots are named, into a new bag beside them. What it has no
    /// room for lies next to it.
    /// </summary>
    /// <returns>How many things came off, and the names of those that didn't.</returns>
    private (int Count, List<string> Kept) Pack(EntityUid body, HashSet<string>? only = null)
    {
        var kept = new List<string>();
        var off = new List<EntityUid>();
        if (only == null && TryComp<HandsComponent>(body, out var hands))
        {
            foreach (var hand in hands.Hands.Values.ToList())
            {
                if (hand.HeldEntity is not { } held || HasComp<VirtualItemComponent>(held) || Find(body, held) is not { } at)
                    continue;

                if (WhyHeld(body, held, at, out _) != null)
                {
                    kept.Add(Name(held));
                    continue;
                }

                Detach(body, held, at);
                off.Add(held);
            }
        }

        // What hangs on something else goes first, or it would fall off with it.
        foreach (var (slot, item, held) in Slots(body).OrderByDescending(worn => DependsOnAnother(body, worn.Slot)))
        {
            if (only != null && !only.Contains(slot))
                continue;

            // Put away meanwhile, as a helmet is with its suit.
            if (!_inventory.TryGetSlotEntity(body, slot, out var still) || still != item || Find(body, item) is not { } at)
                continue;

            if (held != null)
            {
                kept.Add(Name(item));
                continue;
            }

            var hung = Detach(body, item, at);
            off.Add(item);
            foreach (var (_, fell) in hung)
            {
                if (!TerminatingOrDeleted(fell) && !_containers.IsEntityInContainer(fell))
                    off.Add(fell);
            }
        }

        off.RemoveAll(item => TerminatingOrDeleted(item));
        if (off.Count == 0)
            return (0, kept);

        var bag = SpawnNextToOrDrop(Bag, body);
        foreach (var item in off)
        {
            if (!_storage.Insert(bag, item, out _, playSound: false, stackAutomatically: false))
                Drop(body, item);
        }

        return (off.Count, kept);
    }

    /// <summary>
    /// What they wear, by slot, with why it doesn't come off. A part that belongs to something else they wear, such as a
    /// hardsuit's helmet, is left out: it goes with that.
    /// </summary>
    private List<(string Slot, EntityUid Item, string? Held)> Slots(EntityUid body)
    {
        var worn = new List<(string, EntityUid, string?)>();
        if (!_inventory.TryGetSlots(body, out var slots))
            return worn;

        foreach (var slot in slots)
        {
            if (!_inventory.TryGetSlotEntity(body, slot.Name, out var item) || HasComp<VirtualItemComponent>(item)
                || TryComp<AttachedClothingComponent>(item, out var attached) && Exists(attached.AttachedUid)
                || Find(body, item.Value) is not { } at)
                continue;

            worn.Add((slot.Name, item.Value, WhyHeld(body, item.Value, at, out _)));
        }

        return worn;
    }

    private bool DependsOnAnother(EntityUid body, string slot)
    {
        return _inventory.TryGetSlot(body, slot, out var definition) && definition.DependsOn != null;
    }

    private static string Join(IEnumerable<string> names)
    {
        return string.Join(", ", names);
    }
}
