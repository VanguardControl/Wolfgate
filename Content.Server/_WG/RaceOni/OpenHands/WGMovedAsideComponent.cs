using Robust.Shared.Map;

namespace Content.Server._WG.RaceOni.OpenHands;

/// <summary>
/// Someone who was pushed, thrown or otherwise put somewhere else a moment ago. Nobody can do it to them again until
/// <see cref="Until"/>.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGMovedAsideComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Where they set off and where they are meant to stop; null once they have.</summary>
    [ViewVariables]
    public EntityCoordinates? From;

    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>When the way is over at the latest.</summary>
    [ViewVariables]
    public TimeSpan Lands;

    /// <summary>Who did it, and the damage waiting at the end if something solid stops them.</summary>
    [ViewVariables]
    public EntityUid By;

    [ViewVariables]
    public float WallDamage;
}
