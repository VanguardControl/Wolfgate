using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AsfArchive;

/// <summary>
/// Lets people file and read reports at this object. It adds the window and a verb of its own, so it can sit on something
/// that already has another window. If the object needs power, so do the records.
/// </summary>
[RegisterComponent, Access(typeof(WGAsfArchiveSystem))]
public sealed partial class WGAsfArchiveComponent : Component
{
    /// <summary>The lore book page the window's button opens; no button without one.</summary>
    [DataField]
    public ProtoId<GuideEntryPrototype>? Lore;

    /// <summary>What each viewer is looking at: the page and the search.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, (int Page, string Query)> Views = new();
}

/// <summary>A report that waits for an ASF member to accept it. It is gone when the round ends.</summary>
public sealed class WGWaitingReport
{
    /// <summary>Below zero, so staff can tell it from a kept one.</summary>
    public required int Id;
    public required Guid User;

    /// <summary>The character's own name, whatever they were disguised as.</summary>
    public required string Character;
    public required string Title;
    public required string Text;
    public required string Author;
    public required DateTime Time;

    /// <summary>Whether it is on its way to the database.</summary>
    public bool Saving;
}
