using Content.Shared.Body.Part;

namespace Content.Shared._WG.Wolfmed.Wounds;

/// <summary>
/// On a dismemberment wound: which part it is the stump of. The stump sits on the parent part, and a torso can hold
/// several, so the wound itself remembers. Set by <c>WolfmedStumpTagSystem</c> when a limb is torn off.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedStumpComponent : Component
{
    [DataField]
    public BodyPartType PartType = BodyPartType.Other;

    [DataField]
    public BodyPartSymmetry Symmetry = BodyPartSymmetry.None;

    /// <summary>The slot the part was in, as a custom body may have several of a type and side on one part.</summary>
    [DataField]
    public string? Slot;
}

/// <summary>
/// On an amputation-consequence wound: which stump it belongs to. Kept separate from
/// <see cref="WolfmedStumpComponent"/> so existing stump consumers only see the dismemberment wound.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedStumpConsequenceComponent : Component
{
    [DataField]
    public BodyPartType PartType = BodyPartType.Other;

    [DataField]
    public BodyPartSymmetry Symmetry = BodyPartSymmetry.None;

    [DataField]
    public string? Slot;
}
