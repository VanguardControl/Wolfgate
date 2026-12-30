namespace Content.Server._WG.Liquids;

/// <summary>A hull that sank this round, which rises again once it is sealed and dry. Mapped wrecks never have it.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSunkHullComponent : Component
{
    /// <summary>Flood steps in a row the hull has been found dry.</summary>
    public int DrySteps;

    /// <summary>Whether the crew have been told something holds the hull down, so they are told once.</summary>
    public bool Warned;
}
