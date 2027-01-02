namespace Content.Shared._WG.Psionics.Counters;

/// <summary>
/// Raised broadcast on a sunk psion that a noise grenade throws out of the Undertow. The Sink code surfaces them;
/// the grenade stuns them itself.
/// </summary>
[ByRefEvent]
public record struct WGPsionicForcedUpEvent(EntityUid Psion)
{
    /// <summary>Set by whatever surfaced them.</summary>
    public bool Handled;
}
