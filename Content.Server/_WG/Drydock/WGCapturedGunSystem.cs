using System.Globalization;
using System.Linq;
using Content.Server._WG.BankLedger;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Companies;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.RoundAllowance;
using Content.Server.Cargo.Systems;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._WG.BankLedger;
using Content.Shared.Examine;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Guns off captured ships. A dreadnought's guns are worth several times what a chop shop pays for all of it, so what cargo
/// and shipyards pay for them comes out of the same cap, whoever sells them and wherever they were mounted since, and counts
/// toward the seller's round allowance.
/// </summary>
public sealed partial class WGCapturedGunSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private WGAllowanceSystem _allowance = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private WGCompanySystem _companies = default!;
    [Dependency] private WGScionSaleSystem _scions = default!;

    /// <summary>The console whose cap applies.</summary>
    private static readonly EntProtoId ChopShop = "WGComputerChopShop";

    public override void Initialize()
    {
        base.Initialize();
        // After a Scion in the same sale, so that the price shown takes the allowance in the order the sale does.
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale, after: [typeof(WGScionSaleSystem)]);
        SubscribeLocalEvent<WGPalletAppraisalEvent>(OnAppraisal, after: [typeof(WGScionSaleSystem)]);
        SubscribeLocalEvent<WGCapturedGunComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Marks the guns mounted on a ship no player bought. Encounters call it once a ship has all of its guns.</summary>
    public void MarkGuns(EntityUid ship)
    {
        var account = EnsureComp<WGHullAccountComponent>(ship).Account;
        var children = Transform(ship).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<HardpointAnchorableOnlyComponent>(child))
                EnsureComp<WGCapturedGunComponent>(child).Account = account;
        }
    }

    /// <summary>Keeps the mark on a gun that is packed or unpacked, which makes a new entity of it.</summary>
    public void Carry(EntityUid from, EntityUid to)
    {
        if (TryComp<WGCapturedGunComponent>(from, out var gun))
            EnsureComp<WGCapturedGunComponent>(to).Account = gun.Account;
    }

    /// <summary>How much of the price of the captured guns aboard a ship is over their caps, which a shipyard doesn't pay.</summary>
    public int MountedOverCap(EntityUid ship)
    {
        return (int) Math.Ceiling(OverCap(Mounted(ship), uid => MountedPrice(ship, uid), out _));
    }

    /// <summary>
    /// Counts the captured guns aboard a ship as sold with it: at their appraised price up to the caps, on the caps and the
    /// seller's round allowance. The allowance doesn't lower a ship's price.
    /// </summary>
    public void CountMounted(EntityUid ship, EntityUid seller)
    {
        OverCap(Mounted(ship), uid => MountedPrice(ship, uid), out var paid);
        var price = UseUp(paid);
        if (price > 0 && CompOrNull<ActorComponent>(seller)?.PlayerSession is { } session)
            _allowance.Charge(WGAllowanceSource.CapturedHull, session.UserId, price, lump: true, log: false);
    }

    private List<EntityUid> Mounted(EntityUid ship)
    {
        var guns = new List<EntityUid>();
        var query = AllEntityQuery<WGCapturedGunComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship)
                guns.Add(uid);
        }

        return guns;
    }

    /// <summary>What a gun adds to the appraisal of the ship it is on; a claimed hulk is worth only part of its fittings.</summary>
    private double MountedPrice(EntityUid ship, EntityUid gun)
    {
        var appraised = new WGGridAppraisedEvent(ship, _pricing.GetPrice(gun, false));
        RaiseLocalEvent(ship, ref appraised);
        return appraised.Price;
    }

    /// <summary>What the cap leaves for one captured ship's guns: no limit when the cap is off.</summary>
    private double Left(WGHullAccount account)
    {
        if (!_prototype.TryIndex(ChopShop, out var console) || !console.TryComp<WGDrydockChopShopComponent>(out var chop, Factory)
            || chop.CapturedCap <= 0)
            return double.PositiveInfinity;

        return Math.Max(0, chop.CapturedCap - account.Used);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        var (grid, modifier) = (args.Grid, args.Modifier);
        args.Cut += OverCap(args.Goods, uid => PalletPrice(uid, grid, modifier), out var sold);
        var price = UseUp(sold);
        if (price <= 0)
            return;

        var session = CompOrNull<ActorComponent>(args.Seller)?.PlayerSession;
        var paid = session == null ? price : _allowance.Charge(WGAllowanceSource.CapturedHull, session.UserId, price, lump: true).Paid;
        args.Cut += price - paid;

        // What the seller's company takes never becomes cash.
        var cash = paid - _companies.CutFor(session, paid);
        _ledger.RecordCash(session?.UserId, session == null ? null : _companies.PlayedSlot(session), WGBankLedgerKind.ChopShop, cash,
            Loc.GetString("wg-bank-ledger-note-captured-guns"));
    }

    private void OnAppraisal(ref WGPalletAppraisalEvent args)
    {
        var (grid, modifier) = (args.Grid, args.Modifier);
        args.Cut += OverCap(args.Goods, uid => PalletPrice(uid, grid, modifier), out var sold);
        var price = (int) sold.Values.Sum();
        if (price <= 0 || CompOrNull<ActorComponent>(args.Viewer)?.PlayerSession.UserId is not { } viewer)
            return;

        var scions = _allowance.Counts(WGAllowanceSource.Scion) ? _scions.ScionPrice(args.Goods, grid, modifier) : 0;
        args.Cut += price - _allowance.Quote(WGAllowanceSource.CapturedHull, viewer, price, lump: true, already: scions);
    }

    private double PalletPrice(EntityUid uid, EntityUid grid, double modifier)
    {
        return _pricing.GetPriceWithVendingDiscount(uid, grid, includeContents: false) * modifier;
    }

    /// <summary>Takes what is paid for guns off the caps of the ships they came off, and returns the sum in whole thalers.</summary>
    private static int UseUp(Dictionary<WGHullAccount, double> paid)
    {
        foreach (var (account, amount) in paid)
        {
            account.Used += (int) Math.Ceiling(amount);
        }

        return (int) paid.Values.Sum();
    }

    /// <summary>
    /// How much of the price of some goods is over the caps of the ships their guns came off, and what is left to pay for each
    /// ship's. Guns off a ship that staff gave to a player aren't captured.
    /// </summary>
    private double OverCap(IEnumerable<EntityUid> goods, Func<EntityUid, double> worth, out Dictionary<WGHullAccount, double> paid)
    {
        paid = new Dictionary<WGHullAccount, double>();
        var over = 0.0;
        foreach (var uid in goods)
        {
            if (!TryComp<WGCapturedGunComponent>(uid, out var gun) || gun.Account.Bought)
                continue;

            var price = worth(uid);
            var spent = paid.GetValueOrDefault(gun.Account);
            var pays = Math.Clamp(Left(gun.Account) - spent, 0.0, Math.Max(0.0, price));
            paid[gun.Account] = spent + pays;
            over += price - pays;
        }

        return over;
    }

    private void OnExamined(Entity<WGCapturedGunComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && !ent.Comp.Account.Bought && Left(ent.Comp.Account) is var left && double.IsFinite(left))
            args.PushMarkup(Loc.GetString("drydock-captured-gun-examine", ("left", left.ToString("N0", CultureInfo.InvariantCulture))));
    }
}
