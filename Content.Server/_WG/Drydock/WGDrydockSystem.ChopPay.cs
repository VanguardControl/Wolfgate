using Content.Server._WG.BankLedger;
using Content.Shared._WG.BankLedger;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Drydock;

/// <summary>What a chop shop's console prints for a break, and the entry it leaves in the books.</summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private WGBankLedgerSystem _chopLedger = default!;

    private void InitializeChopPay()
    {
        SubscribeLocalEvent<WGChopPayComponent, ComponentShutdown>(OnChopPayShutdown);
        // Before the round's books are closed.
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnChopRoundEnd,
            before: [typeof(WGBankLedgerSystem), typeof(WGEconomyDumpSystem)]);
    }

    /// <summary>Settles what a break pays when it starts: the hull's price now, for whoever started it.</summary>
    private void StartChopPay(EntityUid console, WGDrydockJobComponent job)
    {
        RemComp<WGChopPayComponent>(console);
        var pay = AddComp<WGChopPayComponent>(console);
        pay.User = job.PayerUser;
        pay.Slot = pay.User is { } user ? _chopLedger.PlayedSlot(user) : null;
        pay.Ship = Name(job.Ship);
        pay.Price = pay.Pay = job.CashTotal;
    }

    /// <summary>
    /// Counts part of a hull's price as used up and returns the bills it prints: the same share of the break's pay.
    /// </summary>
    private int ChopBills(EntityUid console, int price)
    {
        if (!TryComp<WGChopPayComponent>(console, out var pay) || pay.Price <= 0)
            return price;

        pay.Used = Math.Min(pay.Price, pay.Used + price);
        var bills = (int) ((long) pay.Pay * pay.Used / pay.Price) - pay.Printed;
        pay.Printed += bills;
        return bills;
    }

    /// <summary>Thalers a console has printed for the break it is on.</summary>
    private int ChopPrinted(EntityUid console)
    {
        return CompOrNull<WGChopPayComponent>(console)?.Printed ?? 0;
    }

    private void OnChopPayShutdown(Entity<WGChopPayComponent> ent, ref ComponentShutdown args)
    {
        SettleChopPay(ent.Comp);
    }

    private void OnChopRoundEnd(RoundRestartCleanupEvent args)
    {
        var breaks = AllEntityQuery<WGChopPayComponent>();
        while (breaks.MoveNext(out _, out var pay))
        {
            SettleChopPay(pay);
        }
    }

    /// <summary>Books a break's pay once, when it ends.</summary>
    private void SettleChopPay(WGChopPayComponent pay)
    {
        if (pay.Settled)
            return;

        pay.Settled = true;
        _chopLedger.RecordCash(pay.User, pay.Slot, WGBankLedgerKind.ChopShop, pay.Printed, pay.Ship);
    }
}
