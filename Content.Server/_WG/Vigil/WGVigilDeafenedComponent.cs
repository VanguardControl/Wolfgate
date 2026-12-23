namespace Content.Server._WG.Vigil;

/// <summary>Deafened for a moment by a bang while listening.</summary>
[RegisterComponent, Access(typeof(WGVigilSystem))]
public sealed partial class WGVigilDeafenedComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
