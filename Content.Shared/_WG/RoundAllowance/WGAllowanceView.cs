using Robust.Shared.Serialization;

namespace Content.Shared._WG.RoundAllowance;

/// <summary>The most a player is paid from the counted sources this round, and what is left of it.</summary>
[Serializable, NetSerializable]
public sealed record WGAllowanceView(long Limit, long Left);
