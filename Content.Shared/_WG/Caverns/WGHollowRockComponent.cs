namespace Content.Shared._WG.Caverns;

/// <summary>On a cavern of solid rock with rooms cut into it: only the rock near an opened tile is grown, and the rest once somebody digs that far.</summary>
[RegisterComponent]
public sealed partial class WGHollowRockComponent : Component
{
    /// <summary>Tiles opened since the last look, whose rock has yet to be grown.</summary>
    [ViewVariables]
    public readonly List<Vector2i> Opened = new();
}
