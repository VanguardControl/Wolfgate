using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook;

/// <summary>
/// Regroups the guidebook's contents tree by entry ID. Entries it doesn't mention keep their upstream parent and order.
/// IDs are plain strings so a layout can name an entry another module adds; an ID with no entry is skipped.
/// </summary>
[Prototype("wgGuideLayout")]
public sealed partial class WGGuideLayoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The top-level entries, in display order.</summary>
    [DataField]
    public List<string> Roots = new();

    /// <summary>Entries moved under a parent: parent ID to child IDs, in order, ahead of the parent's other children.</summary>
    [DataField]
    public Dictionary<string, List<string>> Place = new();

    /// <summary>Entries that get no row. Their children go with them unless placed elsewhere.</summary>
    [DataField]
    public List<string> Hide = new();

    /// <summary>Icons for entries whose prototypes live in other modules, used when the entry sets none itself.</summary>
    [DataField]
    public Dictionary<string, SpriteSpecifier> Icons = new();
}
