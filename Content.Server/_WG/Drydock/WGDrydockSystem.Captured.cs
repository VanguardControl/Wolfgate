using Robust.Server.Physics;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Captured hulls: a chop shop pays no more than its cap for a ship no player bought. Bought ships are marked when they
/// are bought and everything else is captured, so a hull can't lose the cap with its encounter mark or by getting a deed.
/// </summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private WGCapturedGunSystem _capturedGuns = default!;

    /// <summary>Marks a ship as bought by a player, who paid for it or for its voucher.</summary>
    public void MarkBought(EntityUid ship)
    {
        EnsureComp<WGHullAccountComponent>(ship).Account.Bought = true;
    }

    /// <summary>Whether a player bought this ship, or the ship this piece came off.</summary>
    public bool IsBought(EntityUid ship)
    {
        return CompOrNull<WGHullAccountComponent>(ship)?.Account.Bought == true;
    }

    /// <summary>Puts the pieces of a split grid on the account of the ship they came off, whichever of them is the hull now.</summary>
    private void ShareHullAccount(GridSplitEvent args)
    {
        var account = EnsureComp<WGHullAccountComponent>(args.Grid).Account;
        foreach (var piece in args.NewGrids)
        {
            if (piece != args.Grid && !TerminatingOrDeleted(piece))
                EnsureComp<WGHullAccountComponent>(piece).Account = account;
        }
    }

    /// <summary>The cap that lowers what a chop shop pays for a ship, or 0 if the ship is worth less or isn't captured.</summary>
    private int CapOn(WGDrydockChopShopComponent chop, EntityUid ship)
    {
        return UncappedPayout(chop, ship) > CapturedLeft(chop, ship) ? chop.CapturedCap : 0;
    }

    /// <summary>What chop shops may still pay for a ship and its pieces: no limit for one a player bought.</summary>
    private int CapturedLeft(WGDrydockChopShopComponent chop, EntityUid ship)
    {
        if (chop.CapturedCap <= 0)
            return int.MaxValue;

        var account = CompOrNull<WGHullAccountComponent>(ship)?.Account;
        return account?.Bought == true ? int.MaxValue : Math.Max(0, chop.CapturedCap - (account?.Used ?? 0));
    }
}
