using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Landings;

/// <summary>What a player is asked at an arch that leads to Wolfgate.</summary>
[Serializable, NetSerializable]
public sealed class WGDenAwayEuiState(string planet) : EuiStateBase
{
    public readonly string Planet = planet;
}

/// <summary>Their answer.</summary>
[Serializable, NetSerializable]
public sealed class WGDenAwayMessage(bool leave) : EuiMessageBase
{
    public readonly bool Leave = leave;
}
