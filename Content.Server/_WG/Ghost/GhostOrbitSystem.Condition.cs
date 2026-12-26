namespace Content.Server._WG.Ghost;

public sealed partial class GhostOrbitSystem
{
    /// <summary>How whole a ship is, 0 to 1, or null when it isn't known. The only place the menu asks for it.</summary>
    private float? ShipCondition(EntityUid grid) => null;
}
