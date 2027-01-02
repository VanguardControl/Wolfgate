namespace Content.Shared._WG.Cleanup;

/// <summary>Raised on a grid once somebody has put something up on it by hand, with an RCD or with a ship repair tool.</summary>
[ByRefEvent]
public readonly record struct WGBuiltOnEvent(EntityUid User);
