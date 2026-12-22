namespace Content.Server._WG.CaelEngineers;

/// <summary>On a station's grid: the parts of its blueprint somebody was already paid to rebuild this round.</summary>
[RegisterComponent, Access(typeof(WGRepairPaySystem))]
public sealed partial class WGRepairPaidComponent : Component
{
    [ViewVariables]
    public HashSet<WGRepairPart> Parts = new();
}

/// <summary>
/// One part of a blueprint: its prototype, or null for the floor, its place in hundredths of a tile and its rotation in
/// degrees. Told by what and where it is, so a blueprint recorded anew doesn't pay for the same wall again.
/// </summary>
public readonly record struct WGRepairPart(string? Prototype, Vector2i Place, int Degrees);