using System.Linq;
using Content.Server._WG.RoundAllowance;
using Content.Shared._WG.Contracts;
using Robust.Shared.Network;

namespace Content.Server._WG.Contracts;

/// <summary>
/// What a round's earlier contracts take off the next one's pay: the round allowance, and the falloff for delivery contracts
/// of one kind. Deposits and refunds are the holder's own money and are never lowered.
/// </summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGAllowanceSystem _allowance = default!;

    /// <summary>Delivery contracts each account was paid for this round, by kind, and those each crew was.</summary>
    private readonly Dictionary<(NetUserId User, string Kind), int> _delivered = new();
    private readonly Dictionary<(int Crew, string Kind), int> _crewDelivered = new();

    /// <summary>The share of the pay the next delivery contract of a kind pays after <paramref name="done"/> of them.</summary>
    public static float RepeatShare(int done, int free, float step, float least)
    {
        return Math.Clamp(1f - step * Math.Max(0, done - Math.Max(0, free) + 1), Math.Clamp(least, 0f, 1f), 1f);
    }

    /// <summary>Whether a contract's work is taking goods or parcels somewhere.</summary>
    private static bool IsDelivery(WGContractPrototype proto)
    {
        return proto.Objective is WGContractSupply or WGContractCourier or WGContractMailRun;
    }

    /// <summary>
    /// The share of its pay an offer would pay a player: by the most of its kind that they, a crewmate or their crew did, and
    /// those the crew holds now. So neither a new crew nor a new signatory starts over.
    /// </summary>
    private float RepeatShare(NetUserId user, WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        if (!_cfg.GetCVar(WGContractCVars.RepeatFalloff) || !IsDelivery(proto))
            return 1f;

        var done = Delivered(user, proto.ID) + ActiveForCrew(user).Count(held => held != contract && held.Prototype == contract.Prototype);
        return RepeatShare(done, _cfg.GetCVar(WGContractCVars.RepeatFree), _cfg.GetCVar(WGContractCVars.RepeatStep),
            _cfg.GetCVar(WGContractCVars.RepeatLeast));
    }

    /// <summary>
    /// The share of its pay a live contract pays: the lower of what its signatory was offered and what whoever is paid would
    /// be offered now. So signing outside a crew and joining it afterwards gains nothing.
    /// </summary>
    private float PaidRepeatShare(WGContract contract, WGContractHolder holder)
    {
        var proto = _proto.Index(contract.Prototype);
        if (!_cfg.GetCVar(WGContractCVars.RepeatFalloff) || !IsDelivery(proto))
            return contract.RepeatShare;

        var done = (contract.Signatures?.ToList() ?? PaidCrew(holder)).Append(holder).Max(member => Delivered(member.User, proto.ID));
        return Math.Min(contract.RepeatShare, RepeatShare(done, _cfg.GetCVar(WGContractCVars.RepeatFree),
            _cfg.GetCVar(WGContractCVars.RepeatStep), _cfg.GetCVar(WGContractCVars.RepeatLeast)));
    }

    private int Delivered(NetUserId user, string kind)
    {
        var done = _crews.CrewMembers(user).Append(user).Max(member => _delivered.GetValueOrDefault((member, kind)));
        return _crews.CrewIdOf(user) is { } crew ? Math.Max(done, _crewDelivered.GetValueOrDefault((crew, kind))) : done;
    }

    /// <summary>Counts a finished delivery contract for its crew and everyone it paid.</summary>
    private void CountDelivery(WGContract contract, WGContractHolder holder)
    {
        var proto = _proto.Index(contract.Prototype);
        if (!IsDelivery(proto))
            return;

        var done = Delivered(holder.User, proto.ID) + 1;
        foreach (var member in contract.Signatures?.ToList() ?? PaidCrew(holder))
        {
            _delivered[(member.User, proto.ID)] = _delivered.GetValueOrDefault((member.User, proto.ID)) + 1;
        }

        if (_crews.CrewIdOf(holder.User) is { } crew)
            _crewDelivered[(crew, proto.ID)] = done;
    }

    /// <summary>Shows an offer at the pay it would have for this viewer, and says why it is lower.</summary>
    private void ShowRepeatShare(WGContractView view, WGContract contract, NetUserId viewer, int crewSize)
    {
        var share = RepeatShare(viewer, contract);
        if (share >= 1f)
            return;

        SetPay(view, contract, crewSize, share);
        view.Reward = (int) Math.Round(contract.Reward * share);
        view.Briefing += "\n\n" + Loc.GetString("wg-contract-repeat-pay", ("percent", Percent(share)));
    }

    /// <summary>Pays income from a story, less what the round allowance takes off. Returns whether it landed, and how much it is.</summary>
    private (bool Paid, int Amount) PayEarned(WGContractHolder holder, int amount, string title)
    {
        var earned = _allowance.Charge(WGAllowanceSource.Contract, holder.User, amount).Paid;
        return (Pay(holder, earned, title), earned);
    }
}
