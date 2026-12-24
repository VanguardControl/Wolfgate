using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Server-authoritative item tray of an SS13-style cyborg. Installed modules populate the tray with their tools
/// and equipment and the cyborg selects up to <see cref="MaxSlots"/> of them as active hands.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BorgModuleTrayComponent : Component
{
    /// <summary>The number of module slots a cyborg has, matching SS13's three hand slots.</summary>
    [DataField]
    public int MaxSlots = 3;

    /// <summary>The item currently selected in each module slot.</summary>
    [ViewVariables]
    public List<EntityUid?> Slots = new() { null, null, null };

    /// <summary>The module the item in each module slot came from.</summary>
    [ViewVariables]
    public List<EntityUid?> SlotModules = new() { null, null, null };

    /// <summary>The tray entry index bound to each module slot, or -1 when empty.</summary>
    [ViewVariables]
    public List<int> SlotIndexes = new() { -1, -1, -1 };

    /// <summary>Whether the tray entry bound to each module slot is a droppable (gripper) entry.</summary>
    [ViewVariables]
    public List<bool> SlotDroppable = new() { false, false, false };

    /// <summary>The module slot whose item is the active hand, or -1 when none is active.</summary>
    [ViewVariables]
    public int ActiveSlot = -1;

    /// <summary>Slot indices ordered from least to most recently used.</summary>
    [ViewVariables]
    public List<int> SlotOrder = new();

    /// <summary>The legacy per-module hand selection, if any, used for compatibility.</summary>
    [ViewVariables]
    public EntityUid? LegacyModule;

    /// <summary>Whether the default tray selection has already been made.</summary>
    [ViewVariables]
    public bool AutoStarted;

    /// <summary>The tray entries built from the currently installed modules.</summary>
    [ViewVariables]
    public List<BorgTrayItemEntry> Entries = new();

    /// <summary>Alias for <see cref="Entries"/>.</summary>
    public List<BorgTrayItemEntry> Items => Entries;

    /// <summary>Alias for <see cref="MaxSlots"/>.</summary>
    public int SlotCount => MaxSlots;
}

/// <summary>One piece of equipment provided by an installed module.</summary>
public sealed class BorgTrayItemEntry
{
    public EntityUid Module;
    public int Index;
    public bool Droppable;
    public string Prototype = string.Empty;
    public string Name = string.Empty;
    public string? ModuleId;
    public EntityUid? Item;
}
