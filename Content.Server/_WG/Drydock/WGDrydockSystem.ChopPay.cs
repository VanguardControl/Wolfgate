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

    /// <summary>Notes who a break pays when it starts.</summary>
    private void StartChopPay(EntityUid console, WGDrydockJobComponent job)
    {
        RemComp<WGChopPayComponent>(console);
        var pay = AddComp<WGChopPayComponent>(console);
        pay.User = job.PayerUser;
        pay.Slot = pay.User is { } user ? _chopLedger.PlayedSlot(user) : null;
        pay.Ship = Name(job.Ship);
    }

    /// <summary>
    /// Notes the bills printed for part of a hull's price. Only what is broken is ever counted, so a break that is stopped or
    /// shares its hull with another berth is booked like any other.
    /// </summary>
    private void NoteBills(EntityUid console, int price)
    {
        if (TryComp<WGChopPayComponent>(console, out var pay))
            pay.Printed += price;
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
