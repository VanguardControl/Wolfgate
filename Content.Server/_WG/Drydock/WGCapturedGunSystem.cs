using System.Globalization;
using Content.Server._WG.CargoSales;
using Content.Server.Cargo.Systems;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared.Examine;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Guns off captured ships. A dreadnought's guns are worth several times what a chop shop pays for all of it, so what cargo
/// pays for them comes out of the same cap, whoever sells them and wherever they were mounted since.
/// </summary>
public sealed partial class WGCapturedGunSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private PricingSystem _pricing = default!;

    /// <summary>The console whose cap applies.</summary>
    private static readonly EntProtoId ChopShop = "WGComputerChopShop";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
        SubscribeLocalEvent<WGPalletAppraisalEvent>(OnAppraisal);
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

    /// <summary>What the cap leaves for one ship's guns, or null without a cap.</summary>
    private int? Left(WGHullAccount account)
    {
        if (!_prototype.TryIndex(ChopShop, out var console) || !console.TryComp<WGDrydockChopShopComponent>(out var chop, Factory)
            || chop.CapturedCap <= 0)
            return null;

        return Math.Max(0, chop.CapturedCap - account.Used);
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        args.Cut += OverCap(args.Goods, args.Grid, args.Modifier, out var paid);
        foreach (var (account, amount) in paid)
        {
            account.Used += (int) Math.Ceiling(amount);
        }
    }

    private void OnAppraisal(ref WGPalletAppraisalEvent args)
    {
        args.Cut += OverCap(args.Goods, args.Grid, args.Modifier, out _);
    }

    /// <summary>How much of the price of some goods is over the caps of the ships their guns came off, and what is paid for each.</summary>
    private double OverCap(HashSet<EntityUid> goods, EntityUid grid, double modifier, out Dictionary<WGHullAccount, double> paid)
    {
        paid = new Dictionary<WGHullAccount, double>();
        var over = 0.0;
        foreach (var uid in goods)
        {
            if (!TryComp<WGCapturedGunComponent>(uid, out var gun) || Left(gun.Account) is not { } left)
                continue;

            var price = _pricing.GetPriceWithVendingDiscount(uid, grid, includeContents: false) * modifier;
            var spent = paid.GetValueOrDefault(gun.Account);
            var pays = Math.Clamp(left - spent, 0.0, Math.Max(0.0, price));
            paid[gun.Account] = spent + pays;
            over += price - pays;
        }

        return over;
    }

    private void OnExamined(Entity<WGCapturedGunComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && Left(ent.Comp.Account) is { } left)
            args.PushMarkup(Loc.GetString("drydock-captured-gun-examine", ("left", left.ToString("N0", CultureInfo.InvariantCulture))));
    }
}
