using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceOni.StandBehind;

/// <summary>Someone whose raised guard also covers one person close behind them, at the price of their own stamina.</summary>
[RegisterComponent]
public sealed partial class WGGuardianComponent : Component
{
    /// <summary>How far behind them the covered person can be, between the middles of both, in tiles.</summary>
    [DataField]
    public float Range = 1.25f;

    /// <summary>Width, in degrees, of the cone behind them that is covered.</summary>
    [DataField]
    public float RearArc = 150f;

    /// <summary>The swing the guard last paid for on the covered one's behalf, so one sweep never costs it twice.</summary>
    [ViewVariables]
    public GameTick PaidTick;

    [ViewVariables]
    public EntityUid PaidTo;
}
