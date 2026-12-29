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

/// <summary>A payment as the round allowance counted it.</summary>
/// <param name="Amount">The full price.</param>
/// <param name="Exact">What is paid of it, with its fraction: payments made bit by bit add these up and round the sum.</param>
/// <param name="Shares">What was counted for each account; empty when the source isn't limited.</param>
/// <param name="Crews">The crews it was counted for: the seller's own, and for a sale one they left a short while ago.</param>
public sealed record WGAllowanceCharge(int Amount, double Exact, Dictionary<NetUserId, long> Shares, List<int> Crews)
{
    /// <summary>What is paid, in whole thalers.</summary>
    public int Paid => (int) Math.Round(Exact);
}
