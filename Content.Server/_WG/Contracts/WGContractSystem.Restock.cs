using System.Linq;
using Content.Shared._WG.Contracts;
using Robust.Shared.Network;

namespace Content.Server._WG.Contracts;

/// <summary>
/// How often a crew can fill the same delivery order. A few of one kind can be taken in a row; after that the order opens to
/// them again one at a time. Each pays in full.
/// </summary>
public sealed partial class WGContractSystem
{
    /// <summary>Orders of each kind an account filled and that haven't opened again, as of a time.</summary>
    private readonly Dictionary<(NetUserId User, string Kind), (double Orders, TimeSpan At)> _filled = new();

    /// <summary>What is left of a number of filled orders after a time in which one opens again every so many minutes.</summary>
    public static double StillFilled(double orders, TimeSpan passed, float minutes)
    {
        return minutes <= 0f ? 0.0 : Math.Max(0.0, orders - passed.TotalMinutes / minutes);
    }

    /// <summary>Whether a contract's work is taking goods or parcels somewhere.</summary>
    private static bool IsDelivery(WGContractPrototype proto)
    {
        return proto.Objective is WGContractSupply or WGContractCourier or WGContractMailRun;
    }

    /// <summary>
    /// Whether an offer is one that opens again slowly: a delivery anybody may take. Private jobs have their own delay, and a
    /// chapter, a chain's next step, an event's work or an admin's offer is there once.
    /// </summary>
    private bool Restocks(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        return IsDelivery(proto) && proto.Contractor != Fixer && !contract.FollowUp && contract.Story == null
               && !contract.AdminPosted && !IsSectorCopy(contract)
               && _cfg.GetCVar(WGContractCVars.RestockOrders) > 0 && _cfg.GetCVar(WGContractCVars.RestockMinutes) > 0f;
    }

    /// <summary>
    /// Why a crew has to wait for an offer, having filled too many of its kind, or null. What counts is the most that any of
    /// them filled, so neither a new crew nor a new signatory starts over, and those they hold now. An offer held with a favour
    /// is open to whoever spent it.
    /// </summary>
    private string? OutOfStock(NetUserId user, WGContract contract, int crewSize)
    {
        if (!Restocks(contract) || contract.HeldFor?.User == user && _timing.CurTime < contract.HeldUntil)
            return null;

        var held = ActiveForCrew(user).Count(other => other != contract && other.Prototype == contract.Prototype);
        var most = _cfg.GetCVar(WGContractCVars.RestockOrders) + crewSize - 1;
        var over = FilledBy(user, contract.Prototype) + held + 1 - most;
        // A wait of less than a second is none.
        var wait = TimeSpan.FromMinutes(Math.Max(0.0, over) * _cfg.GetCVar(WGContractCVars.RestockMinutes));
        return wait < TimeSpan.FromSeconds(1)
            ? null
            : Loc.GetString("wg-contract-locked-restock", ("minutes", (int) Math.Ceiling(wait.TotalMinutes)));
    }

    private double FilledBy(NetUserId user, string kind)
    {
        var minutes = _cfg.GetCVar(WGContractCVars.RestockMinutes);
        return _crews.CrewMembers(user).Append(user)
            .Max(member => _filled.TryGetValue((member, kind), out var filled)
                ? StillFilled(filled.Orders, _timing.CurTime - filled.At, minutes)
                : 0.0);
    }

    /// <summary>Counts a finished delivery for everyone it paid.</summary>
    private void CountFilled(WGContract contract, WGContractHolder holder)
    {
        if (!Restocks(contract))
            return;

        var orders = FilledBy(holder.User, contract.Prototype) + 1;
        foreach (var member in PaidCrew(holder))
        {
            _filled[(member.User, contract.Prototype)] = (orders, _timing.CurTime);
        }
    }
}
