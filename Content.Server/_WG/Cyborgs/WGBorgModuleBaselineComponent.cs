using Content.Shared._WG.Cyborgs;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// The equipment configuration a module had when it was installed, before any borg upgrades changed it.
/// </summary>
[RegisterComponent]
public sealed partial class WGBorgModuleBaselineComponent : Component
{
    public bool Captured;
    public List<string> FixedItems = new();
    public List<BorgUpgradeItemChange> DroppableItems = new();
}
