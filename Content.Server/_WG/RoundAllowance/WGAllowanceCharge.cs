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
/// <param name="Paid">What is paid of it.</param>
/// <param name="Shares">What was counted for each account; empty when the source isn't counted.</param>
public sealed record WGAllowanceCharge(int Amount, int Paid, Dictionary<NetUserId, int> Shares);

/// <summary>What one account made and spent in the round.</summary>
public sealed class WGAllowanceAccount
{
    /// <summary>Income from the counted sources, at its full price.</summary>
    public long Counted;

    /// <summary>Paid for refits and repairs at a drydock, less refunds.</summary>
    public long ShipCosts;

    /// <summary><see cref="Counted"/> by source.</summary>
    public readonly Dictionary<WGAllowanceSource, long> Sources = new();
}
