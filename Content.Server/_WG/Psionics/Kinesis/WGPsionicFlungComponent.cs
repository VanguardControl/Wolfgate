namespace Content.Server._WG.Psionics.Kinesis;

/// <summary>Flung by Grip and still in the air: it hurts the first person it hits.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPsionicFlungComponent : Component
{
    [DataField]
    public EntityUid Psion;

    [DataField]
    public float Damage;
}
