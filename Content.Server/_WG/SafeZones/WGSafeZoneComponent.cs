namespace Content.Server._WG.SafeZones;

/// <summary>
/// On a station's grid: ships that fire inside its safe zone, or hit it or a ship in the zone from outside, are warned
/// and then carried out by its beam. Give it to a station through its game map's <c>gridComponents</c> or its point of
/// interest's <c>addComponents</c>.
/// </summary>
[RegisterComponent]
public sealed partial class WGSafeZoneComponent : Component
{
    /// <summary>How far the zone reaches from the middle of the station, in metres.</summary>
    [DataField]
    public float Radius = 256f;

    /// <summary>How far from the middle of the station the beam can take a ship, in metres. Further out it is only warned.</summary>
    [DataField]
    public float Reach = 1000f;

    /// <summary>How long a warned ship has to stop firing.</summary>
    [DataField]
    public TimeSpan Grace = TimeSpan.FromSeconds(10);

    /// <summary>How long after its last shot a ship stays warned.</summary>
    [DataField]
    public TimeSpan Memory = TimeSpan.FromSeconds(120);

    /// <summary>How long a ship that was let go is safe from being taken again.</summary>
    [DataField]
    public TimeSpan Rest = TimeSpan.FromSeconds(60);

    /// <summary>The least time between two hails to a ship that keeps firing and can't be taken.</summary>
    [DataField]
    public TimeSpan HailInterval = TimeSpan.FromSeconds(30);

    /// <summary>The longest the beam holds a ship, out of the zone or not.</summary>
    [DataField]
    public TimeSpan HoldLimit = TimeSpan.FromSeconds(150);

    /// <summary>How fast the beam carries a ship, in metres per second.</summary>
    [DataField]
    public float CarrySpeed = 6f;

    /// <summary>How far past the edge a ship's hull is let go, in metres.</summary>
    [DataField]
    public float Clearance = 8f;

    /// <summary>How much further off a ship taken outside the zone is carried, in metres.</summary>
    [DataField]
    public float PushOut = 100f;

    /// <summary>How long the station leaves every ship alone after one of its enemies' NPC ships attacks in the zone.</summary>
    [DataField]
    public TimeSpan RaidPause = TimeSpan.FromSeconds(60);

    /// <summary>Until when a raid keeps the station from acting.</summary>
    [ViewVariables]
    public TimeSpan RaidUntil;
}
