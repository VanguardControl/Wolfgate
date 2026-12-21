namespace Content.Server._WG.PrisonerBags;

/// <summary>Tracks the restraints and life support of a prisoner transport bag.</summary>
[RegisterComponent]
public sealed partial class WGPrisonerBagComponent : Component
{
    [DataField]
    public float BreakoutTime = 240f;

    public bool Resisting;
    public int RestraintVersion;
}
