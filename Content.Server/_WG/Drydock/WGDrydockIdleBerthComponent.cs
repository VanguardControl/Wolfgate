namespace Content.Server._WG.Drydock;

/// <summary>On a berth console whose berth holds a ship nothing is being done on: since when, and how far it is asked to leave.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDrydockIdleBerthComponent : Component
{
    /// <summary>Ship in the berth.</summary>
    [ViewVariables]
    public EntityUid Ship;

    /// <summary>When it came in, or its last work ended.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>When the berth was last looked at. A berth left out for a while, as a locked one is, starts over.</summary>
    public TimeSpan Checked;

    /// <summary>When the ship is cast off, once its crew was warned; null while nobody needs the berth.</summary>
    [ViewVariables]
    public TimeSpan? LeaveAt;

    /// <summary>Whether the crew was reminded shortly before.</summary>
    public bool Reminded;

    /// <summary>Whether the owner, ashore, was given extra time to board.</summary>
    public bool WaitedAshore;

    /// <summary>When the ship, already cast off, is moved clear.</summary>
    public TimeSpan? MoveAt;
}
