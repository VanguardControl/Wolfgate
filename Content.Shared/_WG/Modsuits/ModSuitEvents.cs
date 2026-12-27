using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Power.Components;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Modsuits;

public sealed partial class ModSuitActivateActionEvent : InstantActionEvent;

public sealed partial class ModSuitDeployActionEvent : InstantActionEvent;

public sealed partial class ModModuleActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class ModSuitToggleDoAfterEvent : SimpleDoAfterEvent;

[ByRefEvent]
public record struct ModModuleActivatedEvent(EntityUid Suit, EntityUid? Wearer);

[ByRefEvent]
public record struct ModModuleDeactivatedEvent(EntityUid Suit, EntityUid? Wearer);

[ByRefEvent]
public record struct ModModuleUsedEvent(EntityUid Suit, EntityUid User)
{
    public bool Handled;
}

[ByRefEvent]
public record struct ModModuleActivateAttemptEvent(EntityUid Suit, EntityUid? User)
{
    public bool Cancelled;
    public string? Reason;
}

[ByRefEvent]
public record struct ModModuleInstalledEvent(EntityUid Suit);

[ByRefEvent]
public record struct ModModuleRemovedEvent(EntityUid Suit);

/// <summary>Raised on each module a suit keeps when a replate has swapped its parts for new ones.</summary>
[ByRefEvent]
public record struct ModPartsReplacedEvent(EntityUid Suit);

[ByRefEvent]
public record struct ModSuitWearerChangedEvent(EntityUid? OldWearer, EntityUid? NewWearer);

[ByRefEvent]
public record struct ModSuitUpdatedEvent;

/// <summary>Raised on a suit to ask whether someone other than its wearer may run it.</summary>
[ByRefEvent]
public record struct ModSuitOperatorEvent(EntityUid User)
{
    public bool Allowed;
}

/// <summary>Raised on a suit that is on to ask whether someone may take it off its wearer anyway.</summary>
[ByRefEvent]
public record struct ModSuitSealedUnequipEvent(EntityUid User, EntityUid Wearer)
{
    public bool Allowed;
}

/// <summary>Raised on a suit to find its battery; a handler that answers replaces the core.</summary>
[ByRefEvent]
public record struct ModSuitGetBatteryEvent
{
    public bool Handled;
    public Entity<BatteryComponent>? Battery;
}

[ByRefEvent]
public record struct ModSuitAccessAttemptEvent(EntityUid User)
{
    public bool Cancelled;
}
