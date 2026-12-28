using Robust.Shared.Network;

namespace Content.Server._WG.RoundAllowance;

/// <summary>What a payment is for. Each source has its own switch.</summary>
public enum WGAllowanceSource : byte
{
    CapturedHull,
    Scion,
    Contract,
    Bounty,
    Fragment,
}

/// <summary>A payment as the round allowance counted it: who for, and what is really paid. A refund needs it.</summary>
/// <param name="Amount">The full price.</param>
/// <param name="Paid">What is paid of it.</param>
/// <param name="Shares">What was counted for each account; empty when the source isn't limited.</param>
/// <param name="Crew">The crew it was counted for.</param>
public sealed record WGAllowanceCharge(int Amount, int Paid, Dictionary<NetUserId, long> Shares, int? Crew);
