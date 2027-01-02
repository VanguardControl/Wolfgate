using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Ways;

/// <summary>The Still Mind trait: the body wakes as a latent psion when it starts.</summary>
[RegisterComponent]
public sealed partial class WGStillMindComponent : Component
{
    /// <summary>Woken, and not told yet: the line waits for a player and for their saved record.</summary>
    [DataField]
    public bool Owed;
}

/// <summary>The quiescent lobe: set into a living body it wakes them, once.</summary>
[RegisterComponent]
public sealed partial class WGPsionicLobeComponent : Component
{
    [DataField]
    public bool Spent;

    [DataField]
    public LocId SpentName = "wg-psionics-lobe-spent-name";

    [DataField]
    public LocId SpentDescription = "wg-psionics-lobe-spent-desc";
}

[Serializable, NetSerializable]
public enum WGPsionicLobeVisuals : byte
{
    Spent,
}

/// <summary>An artifact effect: the capstone silence, and a chance to leave each minded person near it latent.</summary>
[RegisterComponent]
public sealed partial class WGXAEStillnessComponent : Component
{
    [DataField]
    public float Range = 4f;

    /// <summary>The chance for each living, minded person in range.</summary>
    [DataField]
    public float Chance = 0.15f;
}
