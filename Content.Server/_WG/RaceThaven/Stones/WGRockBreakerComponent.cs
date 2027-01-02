using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceThaven.Stones;

/// <summary>Breaks a loose rock off a rock face by hand.</summary>
[RegisterComponent, Access(typeof(WGRockBreakerSystem))]
public sealed partial class WGRockBreakerComponent : Component
{
    [DataField]
    public EntProtoId Rock = "DesertStone";

    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(5);
}
