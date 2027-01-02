namespace Content.Server._WG.Encounters;

/// <summary>What keeps a spawned encounter ship from going back to simulation once nobody is near.</summary>
public enum WGKeptReal : byte
{
    /// <summary>Nothing: it goes once everyone has been far enough away for long enough.</summary>
    Nothing,

    /// <summary>Simulation is off, for every encounter or for this one.</summary>
    NeverSimulated,

    /// <summary>Its encounter is over, and cleanup takes it.</summary>
    Resolved,

    /// <summary>An admin started its encounter.</summary>
    Pinned,

    /// <summary>It was a hulk from the start.</summary>
    Derelict,

    /// <summary>Its hull is still being spawned.</summary>
    Building,

    /// <summary>Someone boarded it, docked with it or shot it, NPC ships included.</summary>
    Touched,

    /// <summary>Its crew has raised the alarm.</summary>
    Alerted,

    /// <summary>It has lost crew.</summary>
    LostCrew,

    /// <summary>It is docked with something that is no encounter ship.</summary>
    Docked,
}
