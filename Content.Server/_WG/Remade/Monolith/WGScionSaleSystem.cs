using Content.Server._WG.BankLedger;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Companies;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.BankLedger;
using Robust.Shared.Player;

namespace Content.Server._WG.Remade.Monolith;

/// <summary>Books the cash a Monolith Scion sells for at a cargo pallet under its own name.</summary>
public sealed partial class WGScionSaleSystem : EntitySystem
{
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private WGCompanySystem _companies = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        if (ScionPrice(args.Goods, args.Grid, args.Modifier) is not (> 0 and var price))
            return;

        // What the seller's company takes never becomes cash.
        var session = CompOrNull<ActorComponent>(args.Seller)?.PlayerSession;
        var cash = price - _companies.CutFor(session, price);
        _ledger.RecordCash(session?.UserId, session == null ? null : _companies.PlayedSlot(session), WGBankLedgerKind.Scion, cash,
            Loc.GetString("wg-bank-ledger-note-scion"));
    }

    /// <summary>What the Scions among some goods sell for at a console with the given market rate.</summary>
    private int ScionPrice(HashSet<EntityUid> goods, EntityUid grid, double modifier)
    {
        var price = 0.0;
        foreach (var uid in goods)
        {
            if (HasComp<WGMonolithComponent>(uid))
                price += _pricing.GetPriceWithVendingDiscount(uid, grid) * modifier;
        }

        return (int) price;
    }
}
