using Content.Shared.DoAfter;

namespace Content.Server._WG.WithinReach;

/// <summary>On a player whose Take These or Put Away is going on.</summary>
[RegisterComponent, Access(typeof(WGWithinReachSystem))]
public sealed partial class WGReachRunComponent : Component
{
    /// <summary>The storage, rack or open crate the items go to.</summary>
    [ViewVariables]
    public EntityUid Target;

    /// <summary>Whether the target is a surface and not a storage.</summary>
    [ViewVariables]
    public bool Place;

    /// <summary>Whether only what belongs in the target goes in, as for a belt.</summary>
    [ViewVariables]
    public bool OnlyBelonging;

    /// <summary>The items asked for, and how many of them had their turn.</summary>
    [ViewVariables]
    public List<EntityUid> Items = new();

    [ViewVariables]
    public int Next;

    /// <summary>Until when more items may still come. Set once, so that nobody can keep a run waiting.</summary>
    [ViewVariables]
    public TimeSpan? MoreBy;

    /// <summary>Whether nothing is left to do but to wait for those.</summary>
    [ViewVariables]
    public bool Waiting;

    /// <summary>The up to ten items that move after the wait that is on.</summary>
    [ViewVariables]
    public List<EntityUid> Batch = new();

    [ViewVariables]
    public int Moved;

    /// <summary>Whether something stayed behind because the storage has no room for it.</summary>
    [ViewVariables]
    public bool Full;

    [ViewVariables]
    public DoAfterId? DoAfter;
}
