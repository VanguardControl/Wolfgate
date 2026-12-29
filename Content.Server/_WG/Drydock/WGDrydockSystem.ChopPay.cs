using Content.Server._WG.BankLedger;
using Content.Server._WG.RoundAllowance;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Drydock;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server._WG.Drydock;

/// <summary>What a chop shop's console prints for a break, and the entry it leaves in the books.</summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private WGBankLedgerSystem _chopLedger = default!;
    [Dependency] private WGAllowanceSystem _allowance = default!;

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
        pay.Bought = IsBought(job.Ship);
    }

    /// <summary>What the ship in a chop shop's berth would pay the viewer, which the console shows before the break.</summary>
    private int ChopQuote(EntityUid viewer, WGDrydockConsoleState state)
    {
        if (state.BreakCash <= 0 || GetEntity(state.Ship) is not { } ship || IsBought(ship)
            || CompOrNull<ActorComponent>(viewer) is not { } actor)
            return state.BreakCash;

        return _allowance.Quote(WGAllowanceSource.CapturedHull, actor.PlayerSession.UserId, state.BreakCash, lump: true);
    }

    /// <summary>
    /// Counts part of a hull's price as used up and returns the bills it prints: for a captured ship, what the round allowance
    /// of whoever started the break and of their crew leaves of it now. Only what is broken is ever counted, so a break that
    /// is stopped or shares its hull with another berth pays like any other.
    /// </summary>
    private int ChopBills(EntityUid console, int price)
    {
        if (!TryComp<WGChopPayComponent>(console, out var pay))
            return price;

        pay.Used += price;
        pay.Pay += pay.User is { } seller && !pay.Bought
            ? _allowance.Charge(WGAllowanceSource.CapturedHull, seller, price, lump: true, log: false).Exact
            : price;
        var bills = (int) Math.Round(pay.Pay) - pay.Printed;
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
        if (pay.Printed < pay.Used)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Round allowance: a break of {pay.Ship} started by {pay.User} paid {pay.Printed} of {pay.Used} thalers");
        }

        _chopLedger.RecordCash(pay.User, pay.Slot, WGBankLedgerKind.ChopShop, pay.Printed, pay.Ship);
    }
}
