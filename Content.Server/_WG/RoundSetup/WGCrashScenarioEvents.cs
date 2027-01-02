namespace Content.Server._WG.RoundSetup;

/// <summary>Raised broadcast once a lobby's crash ship hangs in orbit, before anybody boards her.</summary>
[ByRefEvent]
public readonly record struct WGCrashPreparedEvent(EntityUid Hull, int Lobby);

/// <summary>
/// Raised broadcast as a crash ship, or a piece of her, is about to fall, and again if she couldn't. Whoever has moved her to another world's orbit
/// says which world that is.
/// </summary>
[ByRefEvent]
public record struct WGCrashEntryEvent(EntityUid Hull, int Lobby, string Planet);
