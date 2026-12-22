using Content.Server._NF.Market.Systems;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Contracts;
using Content.Server._WG.Remade.Gifts;
using Content.Server.Administration.Logs;
using Content.Server.Station.Systems;
using Content.Shared.Database;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Stacks;

namespace Content.Server._WG.TradeGoods.Systems;

/// <summary>
/// A faction station keeps a share of the materials sold at its pallets: they go into its material silo instead of onto
/// its market. The seller was paid for them, so they can be built with but not ejected, and nothing made from them sells;
/// a member could otherwise sell the same sheets over and over (<see cref="WGMatterSystem"/>).
/// </summary>
public sealed partial class WGFactionStockSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private MarketSystem _stock = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGMatterSystem _matter = default!;
    [Dependency] private WGTradeMarketSystem _market = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
    }

    /// <summary>The share of the materials sold at a station that goes into its faction's silo; 0 where there is none.</summary>
    public float Share(EntityUid station)
    {
        return _contracts.FactionSilo(station) == null ? 0f : Math.Clamp(_market.Profile(null).FactionSiloShare, 0f, 1f);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        if (_station.GetOwningStation(args.Grid) is not { } station || _contracts.FactionSilo(station) is not { } silo)
            return;

        // Summed over the sale, so a pile of small stacks doesn't lose a unit to rounding on each.
        var sold = new Dictionary<string, (int Units, Dictionary<string, int> Makeup)>();
        foreach (var uid in args.Goods)
        {
            if (!TryComp<StackComponent>(uid, out var stack)
                || _stock.WgGood(stack) is not { } good
                || !TryComp<PhysicalCompositionComponent>(uid, out var makeup))
                continue;

            sold[good] = (sold.GetValueOrDefault(good).Units + stack.Count, makeup.MaterialComposition);
        }

        var share = Share(station);
        var stored = 0;
        foreach (var (good, (units, makeup)) in sold)
        {
            var kept = (int) (units * share);
            if (kept <= 0)
                continue;

            var took = false;
            foreach (var (material, volume) in makeup)
            {
                took |= _matter.TryAddTainted(silo, material, volume * kept, "wg-trade-silo-no-eject", "wg-trade-silo-noresale");
            }

            if (!took)
                continue;

            _stock.WgTakeSold(station, good, kept);
            stored += kept;
        }

        if (stored <= 0)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{stored} units of material sold at {ToPrettyString(args.Grid)} went into {ToPrettyString(silo)}");
        if (args.Seller is { } seller && args.Console.IsValid())
            _popup.PopupEntity(Loc.GetString("wg-trade-silo-share", ("count", stored)), args.Console, seller);
    }
}
