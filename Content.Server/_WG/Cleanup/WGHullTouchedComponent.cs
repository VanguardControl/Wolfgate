namespace Content.Server._WG.Cleanup;

/// <summary>
/// On a grid a player's body has been on or within reach of this round, or that broke off one. Whatever is on it may be
/// somebody's, so <see cref="WGHullSweepSystem"/> never takes it.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHullTouchedComponent : Component;
