namespace Content.Shared._WG.RaceGoblin.Kitbash;

/// <summary>Raised on what someone pried or cut a wire with, for jobs that don't go through the tool system's own do-after.</summary>
[ByRefEvent]
public readonly record struct WGToolUsedEvent(EntityUid User);
