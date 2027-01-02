using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>Somebody a psion sent to sleep, because they said they could.</summary>
[RegisterComponent]
public sealed partial class WGPsionicLulledComponent : Component
{
    /// <summary>The tick a surgeon last worked on them. What that does to them doesn't wake them.</summary>
    [ViewVariables]
    public GameTick Worked;
}
