namespace Content.Server._WG.Drydock;

/// <summary>
/// Whether a player bought a ship, and what chop shops have paid for it if nobody did. A hull without one, or with a fresh
/// one, was never bought: an NPC's ship, a wreck, a hulk or one staff spawned. A copy of a sold ship starts without it.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHullAccountComponent : Component
{
    /// <summary>The account, the same object on the hull and on every piece that came off it.</summary>
    [ViewVariables]
    public WGHullAccount Account = new();
}

/// <summary>One ship's account, shared by its hull and all its pieces, so that they are one ship whatever is cut off it.</summary>
public sealed class WGHullAccount
{
    /// <summary>Whether a player bought it. It stays so when the ship is stolen, seized by NPCs or cut up.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool Bought;

    /// <summary>How much of the cap on a captured hull is used up: by chop shops, over all berths and pieces, and by its guns sold as cargo.</summary>
    [ViewVariables]
    public int Used;
}
