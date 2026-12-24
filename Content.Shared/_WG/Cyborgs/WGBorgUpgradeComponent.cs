using Content.Shared.Silicons.Borgs;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// An upgrade chip used on a cyborg. It adds, removes or replaces equipment in the cyborg's installed module
/// configurations. The upgrade lives in the chassis while installed; removing it restores the original equipment.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BorgUpgradeComponent : Component
{
    /// <summary>Borg specialisations this upgrade fits. Empty fits every specialisation.</summary>
    [DataField]
    public List<ProtoId<BorgTypePrototype>> Models = new();

    /// <summary>Alias for <see cref="Models"/>.</summary>
    [DataField]
    public List<ProtoId<BorgTypePrototype>> ModelTypes = new();

    /// <summary>An optional whitelist on the chassis entity itself.</summary>
    [DataField]
    public EntityWhitelist? ModelWhitelist;

    /// <summary>Module entity prototypes this upgrade changes. Empty changes modules by the other filters.</summary>
    [DataField]
    public List<ProtoId<EntityPrototype>> TargetModules = new();

    /// <summary>Alias for <see cref="TargetModules"/>.</summary>
    [DataField]
    public List<ProtoId<EntityPrototype>> Modules = new();

    /// <summary>Module provider IDs this upgrade changes (an <see cref="ItemBorgModuleComponent.ModuleId"/> or equivalent).</summary>
    [DataField]
    public List<string> ModuleIds = new();

    /// <summary>An optional whitelist on the module entity.</summary>
    [DataField]
    public EntityWhitelist? ModuleWhitelist;

    /// <summary>Items added to matching installed modules.</summary>
    [DataField]
    public List<BorgUpgradeItemChange> ItemsToAdd = new();

    /// <summary>Alias for <see cref="ItemsToAdd"/>.</summary>
    [DataField]
    public List<BorgUpgradeItemChange> AddItems = new();

    /// <summary>Items removed from matching installed modules.</summary>
    [DataField]
    public List<BorgUpgradeItemChange> ItemsToRemove = new();

    /// <summary>Alias for <see cref="ItemsToRemove"/>.</summary>
    [DataField]
    public List<BorgUpgradeItemChange> RemoveItems = new();

    /// <summary>Items in matching installed modules overwritten by improved variants.</summary>
    [DataField]
    public List<BorgUpgradeReplacement> ItemsToReplace = new();

    /// <summary>Alias for <see cref="ItemsToReplace"/>.</summary>
    [DataField]
    public List<BorgUpgradeReplacement> ReplaceItems = new();

    /// <summary>Whether more than one of this upgrade may be installed at once.</summary>
    [DataField]
    public bool AllowDuplicates;

    /// <summary>Whether duplicates of an added item are kept. Otherwise adding an item already present is ignored.</summary>
    [DataField]
    public bool AllowDuplicateItems;

    /// <summary>Whether the upgrade can be taken out again.</summary>
    [DataField]
    public bool Removable = true;
}

/// <summary>An item configuration added to or removed from a module by an upgrade.</summary>
[DataDefinition]
public sealed partial class BorgUpgradeItemChange
{
    [DataField(required: true)]
    public EntProtoId Id;

    /// <summary>Whitelist for a droppable hand's placeholder. Ignored for fixed module items.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Whether to put the item in a droppable hand. Left unset, fixed modules add a fixed item.</summary>
    [DataField]
    public bool? Droppable;
}

/// <summary>An item in a module configuration overwritten by an upgrade.</summary>
[DataDefinition]
public sealed partial class BorgUpgradeReplacement
{
    [DataField(required: true)]
    public EntProtoId From;

    [DataField(required: true)]
    public EntProtoId To;

    /// <summary>New whitelist for a replaced droppable hand. Left unset keeps the original whitelist.</summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Whether the replacement is a droppable hand. Left unset keeps the kind of the item being replaced.</summary>
    [DataField]
    public bool? Droppable;
}
