namespace Content.Server._WG.Planets;

/// <summary>A grid that split off an asteroid or a worldgen wreck, still counted as debris.</summary>
[RegisterComponent]
public sealed partial class WGLooseDebrisComponent : Component;

/// <summary>A grid that split off a drone or an encounter's ship, which planets leave alone like the rest of it.</summary>
[RegisterComponent]
public sealed partial class WGWildWreckComponent : Component;
