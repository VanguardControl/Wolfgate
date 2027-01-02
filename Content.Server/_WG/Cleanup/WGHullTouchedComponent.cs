namespace Content.Server._WG.Cleanup;

/// <summary>
/// On a grid a player's body has been on or within reach of this round, that staff made or worked on, that something came
/// aboard from elsewhere, that a player's beam held or ship docked to, or that broke off a hull that is somebody's.
/// <see cref="WGHullSweepSystem"/> leaves it alone for longer after everybody has gone, and for good if <see cref="Lasting"/>.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHullTouchedComponent : Component
{
    /// <summary>
    /// Whether it is more than a visit: staff made or worked on this hull, a player built on it or came into the round on
    /// it, or it broke off an owned ship or a station.
    /// </summary>
    [ViewVariables]
    public bool Lasting;
}
