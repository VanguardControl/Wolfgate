using Robust.Shared.Map;

namespace Content.Server._WG.Wolfden;

/// <summary>Nobody starts building this close to it.</summary>
[RegisterComponent, Access(typeof(WGDenSystem))]
public sealed partial class WGDenRespectComponent : Component
{
    /// <summary>In tiles from its middle.</summary>
    [DataField]
    public float Radius = 7f;
}

/// <summary>Raised when somebody is about to start a structure.</summary>
[ByRefEvent]
public record struct WGBuildHereAttemptEvent(EntityUid User, EntityCoordinates Where)
{
    /// <summary>Why not, for the one who is building. Null lets them.</summary>
    public string? Refused;
}