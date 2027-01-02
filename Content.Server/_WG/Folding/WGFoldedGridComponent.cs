using System.Numerics;
using Robust.Shared.Timing;

namespace Content.Server._WG.Folding;

/// <summary>A grid whose plain pieces are put away where nobody is near. Added by <see cref="WGFoldSystem.Take"/>.</summary>
[RegisterComponent, Access(typeof(WGFoldSystem))]
public sealed partial class WGFoldedGridComponent : Component
{
    /// <summary>What stands or stood on it, by square of <see cref="WGFoldSystem.Side"/> tiles.</summary>
    public readonly Dictionary<Vector2i, WGFold> Folds = new();

    /// <summary>When what stands on it is looked over.</summary>
    public TimeSpan From;

    /// <summary>What is still to be looked over; null until that has begun.</summary>
    public Queue<EntityUid>? Filing;
}

/// <summary>On a piece that something else knows by its uid. It is never put away.</summary>
[RegisterComponent]
public sealed partial class WGFoldExemptComponent : Component;

/// <summary>One square of a grid.</summary>
public sealed class WGFold
{
    /// <summary>The pieces that stand, and the tick by which each was as it had been made.</summary>
    public readonly List<(EntityUid Uid, GameTick Made)> Standing = new();

    /// <summary>The pieces that are put away.</summary>
    public readonly List<WGFoldedPiece> Away = new();

    /// <summary>When somebody was last near.</summary>
    public TimeSpan Near;
}

/// <summary>All that has to be known of a piece to lay it again.</summary>
public readonly record struct WGFoldedPiece(string Proto, Vector2 At, Angle Turn, bool Anchored);
