namespace Content.Server._WG.Cleanup;

/// <summary>
/// On an NPC from when it dies, until it gets up again or a player drags, carries or stores the body.
/// <see cref="WGBodyCleanupSystem"/> takes only bodies with this.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGNpcBodyComponent : Component
{
    [ViewVariables]
    public TimeSpan Died;

    /// <summary>When a body that had to stay is looked at again.</summary>
    [ViewVariables]
    public TimeSpan NotBefore;

    /// <summary>Why it had to stay when it was last looked at.</summary>
    [ViewVariables]
    public string? Kept;

    /// <summary>Whether a dry run has counted it.</summary>
    [ViewVariables]
    public bool Counted;
}
