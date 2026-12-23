using Robust.Shared.Map;

namespace Content.Server._WG.RaceOni.OpenHands;

/// <summary>Someone who was thrown a moment ago. Nobody can throw them again until <see cref="Until"/>.</summary>
[RegisterComponent]
public sealed partial class WGThrownDownComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Where they set off and where they were meant to land; null once they have.</summary>
    [ViewVariables]
    public EntityCoordinates? From;

    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>When the flight is over at the latest.</summary>
    [ViewVariables]
    public TimeSpan Lands;

    /// <summary>Who threw them, and the damage waiting at the end if a wall stops them.</summary>
    [ViewVariables]
    public EntityUid Thrower;

    [ViewVariables]
    public float WallDamage;
}
