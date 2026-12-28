using Robust.Shared.Serialization;

namespace Content.Shared._WG.RoundAllowance;

/// <summary>What a player has left of their round allowance, and their crew of its own.</summary>
[Serializable, NetSerializable]
public sealed class WGAllowanceView
{
    public WGAllowanceStanding Player = new(0, 0, 100);

    /// <summary>Null outside a crew.</summary>
    public WGAllowanceStanding? Crew;
}

/// <summary>
/// Pay counted so far this round, the percentage the next thaler is paid at, and how many more are paid at that; null when
/// it stays so for the rest of the round.
/// </summary>
[Serializable, NetSerializable]
public sealed record WGAllowanceStanding(long Counted, long? Left, int Percent);
