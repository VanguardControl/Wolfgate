using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.PowerCell.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PlayerPanel.Inventory;

/// <summary>What staff can pick from in the Inventory tab.</summary>
public static class WGCarriedRules
{
    /// <summary>The biggest size that goes into a pocket, as the inventory system has it.</summary>
    private static readonly ProtoId<ItemSizePrototype> Pocket = "Small";

    /// <summary>Whether a prototype is a thing that can be given. The server checks it too.</summary>
    public static bool CanGive(EntityPrototype prototype, IComponentFactory factory)
    {
        return !prototype.Abstract && prototype.HasComp<ItemComponent>(factory) && !prototype.HasComp<VirtualItemComponent>(factory);
    }

    /// <summary>
    /// Whether a thing could go to a place, from its prototype alone. It only shortens the list to pick from: the server
    /// asks the game once the thing is there.
    /// </summary>
    public static bool CouldGo(EntityPrototype prototype, WGCarriedKind kind, SlotFlags fits, IComponentFactory factory, IPrototypeManager prototypes)
    {
        switch (kind)
        {
            case WGCarriedKind.Module:
                return prototype.HasComp<BorgModuleComponent>(factory);
            case WGCarriedKind.Cell:
                return prototype.HasComp<PowerCellComponent>(factory);
            case WGCarriedKind.Slot:
                if (prototype.TryComp<ClothingComponent>(out var clothing, factory) && (clothing.Slots & fits) != 0)
                    return true;

                return (fits & SlotFlags.POCKET) != 0
                       && prototype.TryComp<ItemComponent>(out var item, factory)
                       && prototypes.TryIndex(item.Size, out var size)
                       && size <= prototypes.Index(Pocket);
            default:
                return true;
        }
    }
}
