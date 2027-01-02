namespace Content.Server._WG.Drydock;

/// <summary>A ship gun off a ship no player bought, or the flatpack it was packed in. Cargo pays for it out of that ship's cap.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCapturedGunComponent : Component
{
    /// <summary>The account of the ship it came off.</summary>
    [ViewVariables]
    public WGHullAccount Account = new();
}
