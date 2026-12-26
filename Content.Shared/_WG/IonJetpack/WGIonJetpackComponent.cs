namespace Content.Shared._WG.IonJetpack;

/// <summary>A jetpack that runs on a power cell in its slot instead of a gas tank.</summary>
[RegisterComponent]
public sealed partial class WGIonJetpackComponent : Component
{
    /// <summary>Charge spent each second it is on: a medium cell (720) lasts 12 minutes.</summary>
    [DataField]
    public float Draw = 1f;
}
