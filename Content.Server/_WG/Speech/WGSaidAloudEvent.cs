namespace Content.Server._WG.Speech;

/// <summary>
/// Raised broadcast for words said aloud that aren't speech, such as a line a Harpy says back or what an IPC reads out: no radio, recorder or line
/// picks them up, and whoever is near hears them all the same.
/// </summary>
[ByRefEvent]
public readonly record struct WGSaidAloudEvent(EntityUid Source);
