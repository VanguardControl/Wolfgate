namespace Content.Server._WG.Drydock;

/// <summary>
/// On a ship in a berth where nothing is being done on it: since when, and how far it is asked to leave. It goes with the
/// ship, so hopping out and back or changing berths doesn't start it over.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDrydockIdleShipComponent : Component
{
    /// <summary>When it came in, or its last work ended.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>When it was last seen in a berth.</summary>
    [ViewVariables]
    public TimeSpan Checked;

    /// <summary>How much of the time since then counts, which a countdown on hold is put back by.</summary>
    public TimeSpan Step;

    /// <summary>When the ship is cast off, once its crew was warned; null before that.</summary>
    [ViewVariables]
    public TimeSpan? LeaveAt;

    /// <summary>When the ship, already cast off, is moved clear.</summary>
    [ViewVariables]
    public TimeSpan? MoveAt;

    /// <summary>How long the countdown has stood still so far for reasons aboard or around the ship.</summary>
    [ViewVariables]
    public TimeSpan Paused;

    /// <summary>How long the ship's own booking of this berth has kept it from being asked.</summary>
    [ViewVariables]
    public TimeSpan ShieldUsed;

    /// <summary>Whether a booking keeps it from being asked now.</summary>
    public bool Shielded;

    /// <summary>Whether the crew was reminded shortly before the end.</summary>
    public bool Reminded;
}
