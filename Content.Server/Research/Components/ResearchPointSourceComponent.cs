namespace Content.Server.Research.Components;

[RegisterComponent]
public sealed partial class ResearchPointSourceComponent : Component
{
    [DataField]
    public int PointsPerSecond;

    [DataField]
    public bool Active = true;

    // WOLFGATE(Blueprints) START: a faction station's own farm earns while pattern hunts are on, no other does
    /// <summary>What it earns for its faction's server while pattern hunts are on, if that is less than usual.</summary>
    [DataField]
    public int HuntingPointsPerSecond;
    // WOLFGATE END
}
