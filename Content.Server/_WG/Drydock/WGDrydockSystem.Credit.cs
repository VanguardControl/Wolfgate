using System.Linq;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Repair credit: a voucher worth a set sum of repairs to one ship, which a contract pays out in place of cash
/// (Contracts module). It can't be turned back into money: only the cash part of a repair is ever refunded.
/// </summary>
public sealed partial class WGDrydockSystem
{
    private static readonly EntProtoId RepairCredit = "WGDrydockRepairCredit";

    /// <summary>The ship a mob would be issued a voucher or credit for; null when they own none and are aboard none.</summary>
    public EntityUid? RepairShip(EntityUid mob) => VoucherShip(mob);

    /// <summary>Hands a mob repair credit for a ship, on the card they already hold for it if they have one.</summary>
    public EntityUid GiveCredit(EntityUid mob, EntityUid ship, int value)
    {
        if (CreditsFor(mob, ship).FirstOrDefault() is { Owner.Valid: true } held)
        {
            held.Comp.Value += value;
            return held;
        }

        var item = SpawnAttachedTo(RepairCredit, Transform(mob).Coordinates);
        Bind(item, ship);
        EnsureComp<WGDrydockRepairVoucherComponent>(item).Value = value;
        _hands.PickupOrDrop(mob, item);
        return item;
    }

    /// <summary>The repair credit a mob carries that is good for a ship.</summary>
    private List<Entity<WGDrydockRepairVoucherComponent>> CreditsFor(EntityUid mob, EntityUid ship)
    {
        var credits = new List<Entity<WGDrydockRepairVoucherComponent>>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(mob).Concat(_borgItems.StowedItems(mob)))
        {
            if (TryComp<WGDrydockRepairVoucherComponent>(item, out var comp) && comp.Value > 0 && comp.Ship == ship)
                credits.Add((item, comp));
        }

        return credits;
    }

    /// <summary>Starts a repair paid from the actor's credit for this ship, and from their bank for the rest.</summary>
    private bool TryStartCreditRepair(EntityUid console, WGDrydockConsoleComponent comp, EntityUid ship, EntityUid actor,
        List<WGDrydockWorkItem> items)
    {
        var credits = CreditsFor(actor, ship);
        var basePrice = WorkPrice(console, ship, comp, null, items);
        var price = _shipServices.Quote(console, actor, WGShipServiceKind.Drydock, basePrice, out var rule);
        var credit = Math.Min(price, credits.Sum(card => card.Comp.Value ?? 0));
        var due = price - credit;
        if (due > 0 && !TryCharge(console, comp, actor, due))
            return false;

        var left = credit;
        foreach (var card in credits)
        {
            var taken = Math.Min(left, card.Comp.Value ?? 0);
            left -= taken;
            card.Comp.Value -= taken;
            if (card.Comp.Value <= 0)
                QueueDel(card);
        }

        StartJob(console, comp, ship, actor, items, due, refundScale: basePrice > 0 ? due / (float) basePrice : 0f);
        if (TryComp<WGDrydockJobComponent>(console, out var job))
            job.Credit = credit;

        _shipServices.Record(console, actor, WGShipServiceKind.Drydock, ServiceName(null), basePrice, due, rule);
        _popup.PopupCursor(Loc.GetString("wg-drydock-credit-used", ("credit", credit.ToString("N0")), ("cash", due.ToString("N0"))), actor, PopupType.Medium);
        return true;
    }
}
