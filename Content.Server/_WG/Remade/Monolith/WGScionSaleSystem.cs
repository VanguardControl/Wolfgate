using Content.Server._WG.BankLedger;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Companies;
using Content.Server._WG.Remade.Gifts;
using Content.Server._WG.RoundAllowance;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.BankLedger;
using Robust.Shared.Player;

namespace Content.Server._WG.Remade.Monolith;

/// <summary>
/// The sale of a Monolith Scion or its shards at a cargo pallet: it pays what the seller's round allowance leaves of its price, and its
/// cash is booked under its own name.
/// </summary>
public sealed partial class WGScionSaleSystem : EntitySystem
{
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private WGCompanySystem _companies = default!;
    [Dependency] private WGAllowanceSystem _allowance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
        SubscribeLocalEvent<WGPalletAppraisalEvent>(OnAppraisal);
    }

    /// <summary>The console shows whoever looks at it what they would be paid.</summary>
    private void OnAppraisal(ref WGPalletAppraisalEvent args)
    {
        if (ScionPrice(args.Goods, args.Grid, args.Modifier) is > 0 and var price
            && CompOrNull<ActorComponent>(args.Viewer)?.PlayerSession.UserId is { } viewer)
            args.Cut += price - _allowance.Quote(WGAllowanceSource.Scion, viewer, price, lump: true);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        if (ScionPrice(args.Goods, args.Grid, args.Modifier) is not (> 0 and var price))
            return;

        var session = CompOrNull<ActorComponent>(args.Seller)?.PlayerSession;
        var paid = session == null ? price : _allowance.Charge(WGAllowanceSource.Scion, session.UserId, price, lump: true).Paid;
        args.Cut += price - paid;

        // What the seller's company takes never becomes cash.
        var cash = paid - _companies.CutFor(session, paid);
        _ledger.RecordCash(session?.UserId, session == null ? null : _companies.PlayedSlot(session), WGBankLedgerKind.Scion, cash,
            Loc.GetString("wg-bank-ledger-note-scion"));
    }

    /// <summary>What the Scions and shards among some goods sell for at a console with the given market rate.</summary>
    public int ScionPrice(HashSet<EntityUid> goods, EntityUid grid, double modifier)
    {
        var price = 0.0;
        foreach (var uid in goods)
        {
            if (HasComp<WGMonolithComponent>(uid) || HasComp<WGMonolithShardComponent>(uid))
                price += _pricing.GetPriceWithVendingDiscount(uid, grid) * modifier;
        }

        return (int) price;
    }
}
