using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    [Dependency] private DroppableBorgModuleSystem _droppableModules = default!;

    /// <summary>The chassis container holding installed upgrades.</summary>
    public const string UpgradeContainerId = "borg_upgrade";

    private bool _wgRecomputing;

    /// <summary>Initializes SS13-style upgrade installation and removal.</summary>
    public void InitializeUpgrades()
    {
        SubscribeLocalEvent<BorgChassisComponent, BorgRemoveUpgradeBuiMessage>(OnRemoveUpgradeBuiMessage);
        SubscribeLocalEvent<BorgUpgradeComponent, BeforeRangedInteractEvent>(OnUpgradeBeforeRangedInteract);
        SubscribeLocalEvent<BorgUpgradeComponent, EntGotInsertedIntoContainerMessage>(OnUpgradeInserted);
        SubscribeLocalEvent<BorgUpgradeComponent, EntGotRemovedFromContainerMessage>(OnUpgradeRemoved);
        SubscribeLocalEvent<BorgUpgradeComponent, ComponentShutdown>(OnUpgradeShutdown);
        SubscribeLocalEvent<BorgUpgradeComponent, EntityTerminatingEvent>(OnUpgradeTerminating);
        SubscribeLocalEvent<BorgUpgradeComponent, GetVerbsEvent<InteractionVerb>>(OnUpgradeVerbs);
    }

    private Container WgEnsureUpgradeContainer(EntityUid chassis)
    {
        return _container.EnsureContainer<Container>(chassis, UpgradeContainerId);
    }

    /// <summary>The upgrades currently installed in the chassis, in install order.</summary>
    public List<EntityUid> WgGetInstalledUpgrades(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis) ||
            !_container.TryGetContainer(chassis, UpgradeContainerId, out var container))
            return new List<EntityUid>();

        return container.ContainedEntities.Where(uid => !TerminatingOrDeleted(uid)).ToList();
    }

    /// <summary>Alias for <see cref="WgGetInstalledUpgrades"/>.</summary>
    public List<EntityUid> GetInstalledUpgrades(EntityUid chassis)
    {
        return WgGetInstalledUpgrades(chassis);
    }

    private WGBorgModuleBaselineComponent WgEnsureBaseline(EntityUid module)
    {
        var baseline = EnsureComp<WGBorgModuleBaselineComponent>(module);
        if (baseline.Captured)
            return baseline;

        baseline.FixedItems.Clear();
        baseline.DroppableItems.Clear();

        if (TryComp<ItemBorgModuleComponent>(module, out var itemComp))
            baseline.FixedItems.AddRange(itemComp.Items);

        if (HasComp<DroppableBorgModuleComponent>(module))
        {
            foreach (var spec in _droppableModules.WgGetItems(module))
            {
                baseline.DroppableItems.Add(new BorgUpgradeItemChange
                {
                    Id = spec.Id,
                    Whitelist = spec.Whitelist,
                    Droppable = true,
                });
            }
        }

        baseline.Captured = true;
        return baseline;
    }

    private static IReadOnlyList<ProtoId<BorgTypePrototype>> WgModelTypes(BorgUpgradeComponent upgrade)
    {
        return upgrade.Models.Count > 0 ? upgrade.Models : upgrade.ModelTypes;
    }

    private static IReadOnlyList<ProtoId<EntityPrototype>> WgTargetModules(BorgUpgradeComponent upgrade)
    {
        return upgrade.TargetModules.Count > 0 ? upgrade.TargetModules : upgrade.Modules;
    }

    private static IEnumerable<BorgUpgradeItemChange> WgItemsToAdd(BorgUpgradeComponent upgrade)
    {
        return upgrade.ItemsToAdd.Concat(upgrade.AddItems);
    }

    private static IEnumerable<BorgUpgradeItemChange> WgItemsToRemove(BorgUpgradeComponent upgrade)
    {
        return upgrade.ItemsToRemove.Concat(upgrade.RemoveItems);
    }

    private static IEnumerable<BorgUpgradeReplacement> WgItemsToReplace(BorgUpgradeComponent upgrade)
    {
        return upgrade.ItemsToReplace.Concat(upgrade.ReplaceItems);
    }

    private bool WgUpgradeMatchesBorg(EntityUid chassis, BorgUpgradeComponent upgrade)
    {
        var modelTypes = WgModelTypes(upgrade);
        if (modelTypes.Count > 0)
        {
            ProtoId<BorgTypePrototype>? typeId = null;
            if (TryComp<BorgSwitchableTypeComponent>(chassis, out var switchable) && switchable.SelectedBorgType != null)
            {
                typeId = switchable.SelectedBorgType.Value;
            }
            else
            {
                var chassisProto = Prototype(chassis)?.ID;
                if (chassisProto != null)
                {
                    foreach (var borgType in _prototypeManager.EnumeratePrototypes<BorgTypePrototype>())
                    {
                        if (borgType.DummyPrototype.ToString() == chassisProto)
                        {
                            typeId = borgType.ID;
                            break;
                        }
                    }
                }
            }

            if (typeId == null || !modelTypes.Contains(typeId.Value))
                return false;
        }

        if (upgrade.ModelWhitelist != null &&
            _whitelistSystem.IsWhitelistFail(upgrade.ModelWhitelist, chassis))
            return false;

        return true;
    }

    private bool WgUpgradeTargetsModule(BorgUpgradeComponent upgrade, EntityUid module)
    {
        var targetModules = WgTargetModules(upgrade);
        var hasFilter = targetModules.Count > 0 ||
                        upgrade.ModuleIds.Count > 0 ||
                        upgrade.ModuleWhitelist != null;
        if (!hasFilter)
            return true;

        if (targetModules.Count > 0)
        {
            var proto = Prototype(module)?.ID;
            if (proto == null || !targetModules.Any(id => id.ToString() == proto))
                return false;
        }

        if (upgrade.ModuleIds.Count > 0)
        {
            var matched = false;
            if (TryComp<ItemBorgModuleComponent>(module, out var itemComp) &&
                upgrade.ModuleIds.Contains(itemComp.ModuleId))
                matched = true;
            if (TryComp<DroppableBorgModuleComponent>(module, out var dropComp) &&
                upgrade.ModuleIds.Contains(_droppableModules.WgModuleId((module, dropComp))))
                matched = true;

            if (!matched)
                return false;
        }

        if (upgrade.ModuleWhitelist != null &&
            _whitelistSystem.IsWhitelistFail(upgrade.ModuleWhitelist, module))
            return false;

        return true;
    }

    private bool WgPanelOpen(EntityUid chassis)
    {
        return !TryComp<WiresPanelComponent>(chassis, out var panel) || panel.Open;
    }

    private void WgUpgradePopup(EntityUid chassis, string text, EntityUid? user)
    {
        if (user is { } target)
            Popup.PopupEntity(Loc.GetString(text), chassis, target);
    }

    /// <summary>Checks whether an upgrade can be installed in this cyborg.</summary>
    public bool CanInstallUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null, bool popup = false)
    {
        return WgCanInstallUpgrade(chassis, upgrade, user, popup, ignoreSelf: false);
    }

    private bool WgCanInstallUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user, bool popup, bool ignoreSelf)
    {
        if (!WgIsSs13Mode(chassis) ||
            !TryComp<BorgChassisComponent>(chassis, out _) ||
            !TryComp<BorgUpgradeComponent>(upgrade, out var upgradeComp) ||
            TerminatingOrDeleted(chassis) ||
            TerminatingOrDeleted(upgrade))
            return false;

        if (_mobState.IsDead(chassis))
        {
            if (popup)
                WgUpgradePopup(chassis, "wg-borg-upgrade-dead", user);
            return false;
        }

        if (!WgUpgradeMatchesBorg(chassis, upgradeComp))
        {
            if (popup)
                WgUpgradePopup(chassis, "wg-borg-upgrade-incompatible", user);
            return false;
        }

        if (!upgradeComp.AllowDuplicates)
        {
            var proto = Prototype(upgrade)?.ID;
            foreach (var installed in WgGetInstalledUpgrades(chassis))
            {
                if (installed == upgrade)
                {
                    if (ignoreSelf)
                        continue;

                    if (popup)
                        WgUpgradePopup(chassis, "wg-borg-upgrade-duplicate", user);
                    return false;
                }

                if (proto != null && Prototype(installed)?.ID == proto)
                {
                    if (popup)
                        WgUpgradePopup(chassis, "wg-borg-upgrade-duplicate", user);
                    return false;
                }
            }
        }

        var changesItems = upgradeComp.ItemsToAdd.Count > 0 ||
                           upgradeComp.AddItems.Count > 0 ||
                           upgradeComp.ItemsToRemove.Count > 0 ||
                           upgradeComp.RemoveItems.Count > 0 ||
                           upgradeComp.ItemsToReplace.Count > 0 ||
                           upgradeComp.ReplaceItems.Count > 0;
        var hasModuleFilter = WgTargetModules(upgradeComp).Count > 0 ||
                              upgradeComp.ModuleIds.Count > 0 ||
                              upgradeComp.ModuleWhitelist != null;

        if (changesItems && hasModuleFilter)
        {
            var matched = false;
            if (TryComp<BorgChassisComponent>(chassis, out var component) && component.ModuleContainer != null)
            {
                foreach (var module in component.ModuleContainer.ContainedEntities)
                {
                    if (!HasComp<BorgModuleComponent>(module))
                        continue;

                    if (WgUpgradeTargetsModule(upgradeComp, module))
                    {
                        matched = true;
                        break;
                    }
                }
            }

            if (!matched)
            {
                if (popup)
                    WgUpgradePopup(chassis, "wg-borg-upgrade-no-module", user);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Installs an upgrade into a cyborg's chassis, applying its equipment changes to matching installed modules.
    /// </summary>
    public bool TryInstallUpgrade(EntityUid chassis,
        EntityUid upgrade,
        EntityUid? user = null,
        bool checkPanel = false,
        bool popup = false)
    {
        if (!CanInstallUpgrade(chassis, upgrade, user, popup))
            return false;

        if (checkPanel && !WgPanelOpen(chassis))
        {
            if (popup)
                WgUpgradePopup(chassis, "borg-panel-not-open", user);
            return false;
        }

        if (user is { } holder && _hands.IsHolding(holder, upgrade) &&
            !_hands.TryDrop(holder, upgrade))
            return false;

        var container = WgEnsureUpgradeContainer(chassis);
        if (!_container.Insert(upgrade, container, force: true))
            return false;

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user ?? chassis):player} installed upgrade {ToPrettyString(upgrade)} into cyborg {ToPrettyString(chassis)}");

        // Insert raises the container event; recompute also covers direct callers if it didn't.
        WgRecomputeUpgrades(chassis);
        return true;
    }

    /// <summary>Alias for <see cref="TryInstallUpgrade"/>.</summary>
    public bool InstallUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        return TryInstallUpgrade(chassis, upgrade, user);
    }

    /// <summary>Alias for <see cref="TryInstallUpgrade"/>.</summary>
    public bool ApplyUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        return TryInstallUpgrade(chassis, upgrade, user);
    }

    /// <summary>Alias for <see cref="TryInstallUpgrade"/>.</summary>
    public bool TryApplyUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        return TryInstallUpgrade(chassis, upgrade, user);
    }

    /// <summary>Removes an installed upgrade and restores the original module equipment.</summary>
    public bool TryRemoveUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        if (!WgIsSs13Mode(chassis) ||
            !TryComp<BorgChassisComponent>(chassis, out _) ||
            !_container.TryGetContainer(chassis, UpgradeContainerId, out var container) ||
            !container.Contains(upgrade))
            return false;

        if (!TryComp<BorgUpgradeComponent>(upgrade, out var upgradeComp) || !upgradeComp.Removable)
            return false;

        if (!_container.Remove(upgrade, container))
            return false;

        if (user is { } holder)
            _hands.TryPickupAnyHand(holder, upgrade);

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user ?? chassis):player} removed upgrade {ToPrettyString(upgrade)} from cyborg {ToPrettyString(chassis)}");

        WgRecomputeUpgrades(chassis);
        return true;
    }

    /// <summary>Alias for <see cref="TryRemoveUpgrade"/>.</summary>
    public bool RemoveUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        return TryRemoveUpgrade(chassis, upgrade, user);
    }

    /// <summary>Alias for <see cref="TryRemoveUpgrade"/>.</summary>
    public bool UninstallUpgrade(EntityUid chassis, EntityUid upgrade, EntityUid? user = null)
    {
        return TryRemoveUpgrade(chassis, upgrade, user);
    }

    private void OnRemoveUpgradeBuiMessage(Entity<BorgChassisComponent> ent, ref BorgRemoveUpgradeBuiMessage args)
    {
        if (TryGetEntity(args.Upgrade, out var upgrade))
            TryRemoveUpgrade(ent.Owner, upgrade.Value, args.Actor.IsValid() ? args.Actor : null);
    }

    private void OnUpgradeBeforeRangedInteract(Entity<BorgUpgradeComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled ||
            args.Target is not { } target ||
            !HasComp<BorgChassisComponent>(target) ||
            !WgIsSs13Mode(target))
            return;

        args.Handled = true;
        if (!args.CanReach)
            return;

        TryInstallUpgrade(target, ent.Owner, args.User, checkPanel: true, popup: true);
    }

    private void OnUpgradeInserted(Entity<BorgUpgradeComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != UpgradeContainerId ||
            !HasComp<BorgChassisComponent>(args.Container.Owner))
            return;

        var chassis = args.Container.Owner;
        if (!WgIsSs13Mode(chassis))
        {
            _container.Remove(ent.Owner, args.Container);
            return;
        }

        if (!WgCanInstallUpgrade(chassis, ent.Owner, null, popup: false, ignoreSelf: true))
        {
            _container.Remove(ent.Owner, args.Container);
            return;
        }

        WgRecomputeUpgrades(chassis);
    }

    private void OnUpgradeRemoved(Entity<BorgUpgradeComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.ID != UpgradeContainerId ||
            !HasComp<BorgChassisComponent>(args.Container.Owner))
            return;

        if (TerminatingOrDeleted(args.Container.Owner) || !WgIsSs13Mode(args.Container.Owner))
            return;

        WgRecomputeUpgrades(args.Container.Owner);
    }

    private void OnUpgradeShutdown(Entity<BorgUpgradeComponent> ent, ref ComponentShutdown args)
    {
        if (!_container.TryGetContainingContainer(ent.Owner, out var container) ||
            container.ID != UpgradeContainerId ||
            !HasComp<BorgChassisComponent>(container.Owner) ||
            TerminatingOrDeleted(container.Owner) ||
            !WgIsSs13Mode(container.Owner))
            return;

        WgRecomputeUpgrades(container.Owner);
    }

    private void OnUpgradeTerminating(Entity<BorgUpgradeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_container.TryGetContainingContainer(ent.Owner, out var container) ||
            container.ID != UpgradeContainerId ||
            !HasComp<BorgChassisComponent>(container.Owner) ||
            TerminatingOrDeleted(container.Owner) ||
            !WgIsSs13Mode(container.Owner))
            return;

        WgRecomputeUpgrades(container.Owner);
    }

    private void OnUpgradeVerbs(Entity<BorgUpgradeComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract ||
            !HasComp<BorgChassisComponent>(args.User) ||
            !WgIsSs13Mode(args.User) ||
            !_hands.IsHolding(args.User, ent.Owner))
            return;

        var user = args.User;
        var open = WgPanelOpen(user);
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryInstallUpgrade(user, ent.Owner, user, checkPanel: true, popup: true),
            Text = Loc.GetString("wg-borg-install-upgrade-verb"),
            Message = open ? null : Loc.GetString("borg-panel-not-open"),
            Disabled = !open,
        });
    }

    /// <summary>Called before a module's installed event, capturing its original configuration.</summary>
    private void WgOnModulePreInstalled(EntityUid chassis, EntityUid module, BorgChassisComponent component, BorgModuleComponent moduleComp)
    {
        if (!WgIsSs13Mode(chassis))
            return;

        WgInitializeSs13Mode(chassis);
        WgEnsureBaseline(module);
    }

    /// <summary>Called after a module is installed and its installed event ran.</summary>
    private void WgOnModulePostInstalled(EntityUid chassis, EntityUid module, BorgChassisComponent component, BorgModuleComponent moduleComp)
    {
        if (!WgIsSs13Mode(chassis) || TerminatingOrDeleted(chassis))
            return;

        WgRecomputeUpgrades(chassis);
        RefreshModuleTray(chassis);
        UpdateUI(chassis, component);
    }

    /// <summary>Called after a module is uninstalled; restores its original configuration.</summary>
    private void WgOnModuleUninstalled(EntityUid chassis, EntityUid module, BorgChassisComponent component, BorgModuleComponent moduleComp)
    {
        if (!WgIsSs13Mode(chassis) || TerminatingOrDeleted(chassis))
            return;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            if (!TerminatingOrDeleted(module))
                WgClearSlotsForModule(chassis, module);

            if (!TerminatingOrDeleted(module))
                WgApplyModuleConfiguration(chassis, module, new List<EntityUid>());

            RefreshModuleTray(chassis);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        UpdateUI(chassis, component);
    }

    private void WgRecomputeUpgrades(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis) || _wgRecomputing || TerminatingOrDeleted(chassis) ||
            !TryComp<BorgChassisComponent>(chassis, out var component))
            return;

        _wgRecomputing = true;
        try
        {
            var upgrades = WgGetInstalledUpgrades(chassis);
            if (component.ModuleContainer != null)
            {
                foreach (var module in component.ModuleContainer.ContainedEntities.ToList())
                {
                    if (!HasComp<BorgModuleComponent>(module))
                        continue;

                    WgApplyModuleConfiguration(chassis, module, upgrades);
                }
            }

            RefreshModuleTray(chassis);
            UpdateUI(chassis, component);
        }
        finally
        {
            _wgRecomputing = false;
        }
    }

    private bool WgApplyModuleConfiguration(EntityUid chassis, EntityUid module, List<EntityUid> upgrades)
    {
        if (!WgIsSs13Mode(chassis) || !TryComp<BorgModuleComponent>(module, out var moduleComp))
            return false;

        var baseline = WgEnsureBaseline(module);
        var fixedDesired = baseline.FixedItems.ToList();
        var dropDesired = baseline.DroppableItems.Select(WgCloneChange).ToList();

        foreach (var upgradeUid in upgrades)
        {
            if (!TryComp<BorgUpgradeComponent>(upgradeUid, out var upgrade))
                continue;

            if (!WgUpgradeMatchesBorg(chassis, upgrade) || !WgUpgradeTargetsModule(upgrade, module))
                continue;

            WgApplyUpgradeToLists(upgrade, module, fixedDesired, dropDesired);
        }

        var hasFixed = TryComp<ItemBorgModuleComponent>(module, out var itemComp);
        var hasDrop = TryComp<DroppableBorgModuleComponent>(module, out var dropComp);
        var fixedChanged = hasFixed && !itemComp!.Items.SequenceEqual(fixedDesired);
        var dropChanged = hasDrop && !WgDroppableEqual(_droppableModules.WgGetItems(module), dropDesired);
        if (!fixedChanged && !dropChanged)
            return false;

        var installed = moduleComp.Installed && moduleComp.InstalledEntity == chassis;
        var tray = WgEnsureTray(chassis);
        var savedSlots = new List<WgSavedSlot>();
        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            for (var i = 0; i < tray.Slots.Count; i++)
            {
                if (tray.SlotModules[i] != module)
                    continue;

                var dropped = tray.SlotDroppable[i];
                var index = tray.SlotIndexes[i];
                var oldProto = WgModuleEntryPrototype(module, dropped, index);
                var wasActive = tray.ActiveSlot == i ||
                                (TryComp<HandsComponent>(chassis, out var hands) &&
                                 hands.ActiveHand?.Name == WgSlotHandName(i));
                savedSlots.Add(new WgSavedSlot(i, index, dropped, oldProto, wasActive));
                WgClearSlotInternal(chassis, tray, i);
            }

            if (hasFixed)
            {
                if (itemComp!.ItemsCreated)
                    WgReconcileFixedContainer(module, itemComp, fixedDesired);
                itemComp.Items = fixedDesired;
            }

            if (hasDrop)
                WgReconcileDroppable(chassis, module, dropComp!, dropDesired);

            RefreshModuleTray(chassis);

            if (installed && savedSlots.Count > 0 &&
                TryComp<HandsComponent>(chassis, out var restoreHands))
            {
                var restoredEntries = new HashSet<BorgTrayItemEntry>();
                var activeSlot = -1;
                foreach (var saved in savedSlots)
                {
                    var entry = WgFindRestoredEntry(chassis, module, saved, upgrades, restoredEntries);
                    if (entry == null || entry.Item is not { } item || !Exists(item) || TerminatingOrDeleted(item))
                        continue;

                    if (saved.Slot < 0 || saved.Slot >= tray.Slots.Count || tray.SlotModules[saved.Slot] != null)
                        continue;

                    if (WgMoveItemToSlotHand(chassis, restoreHands, tray, saved.Slot, entry, item, bind: true))
                    {
                        restoredEntries.Add(entry);
                        if (saved.WasActive)
                            activeSlot = saved.Slot;
                    }
                }

                if (activeSlot >= 0)
                {
                    _hands.TrySetActiveHand(chassis, WgSlotHandName(activeSlot), restoreHands);
                    tray.ActiveSlot = activeSlot;
                }
            }

            if (TryComp<HandsComponent>(chassis, out var syncHands))
                WgSyncActiveSlot(chassis, tray, syncHands);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        RefreshModuleTray(chassis);
        return true;
    }

    private readonly record struct WgSavedSlot(int Slot, int Index, bool Droppable, string? Prototype, bool WasActive);

    private BorgTrayItemEntry? WgFindRestoredEntry(EntityUid chassis,
        EntityUid module,
        WgSavedSlot saved,
        List<EntityUid> upgrades,
        HashSet<BorgTrayItemEntry> restoredEntries)
    {
        var tray = WgEnsureTray(chassis);
        var candidates = tray.Entries.Where(e => e.Module == module && !restoredEntries.Contains(e)).ToList();

        if (saved.Prototype != null)
        {
            var sameIndex = candidates.FirstOrDefault(e =>
                e.Index == saved.Index &&
                e.Droppable == saved.Droppable &&
                e.Prototype == saved.Prototype);
            if (sameIndex != null)
                return sameIndex;

            var sameProto = candidates.FirstOrDefault(e =>
                e.Prototype == saved.Prototype && e.Droppable == saved.Droppable) ??
                            candidates.FirstOrDefault(e => e.Prototype == saved.Prototype);
            if (sameProto != null)
                return sameProto;

            var replacement = WgResolveUpgradeReplacement(chassis, module, saved.Prototype, upgrades);
            if (replacement != null && replacement != saved.Prototype)
            {
                var replaced = candidates.FirstOrDefault(e =>
                    e.Prototype == replacement && e.Droppable == saved.Droppable) ??
                               candidates.FirstOrDefault(e => e.Prototype == replacement);
                if (replaced != null)
                    return replaced;
            }
        }

        return null;
    }

    private string? WgResolveUpgradeReplacement(EntityUid chassis,
        EntityUid module,
        string prototype,
        List<EntityUid> upgrades)
    {
        var current = prototype;
        for (var pass = 0; pass <= upgrades.Count; pass++)
        {
            var changed = false;
            foreach (var upgradeUid in upgrades)
            {
                if (!TryComp<BorgUpgradeComponent>(upgradeUid, out var upgrade))
                    continue;

                if (!WgUpgradeMatchesBorg(chassis, upgrade) || !WgUpgradeTargetsModule(upgrade, module))
                    continue;

                foreach (var replacement in WgItemsToReplace(upgrade))
                {
                    if (replacement.From.ToString() != current)
                        continue;

                    current = replacement.To.ToString();
                    changed = true;
                }
            }

            if (!changed)
                break;
        }

        return current;
    }

    private static BorgUpgradeItemChange WgCloneChange(BorgUpgradeItemChange change)
    {
        return new BorgUpgradeItemChange
        {
            Id = change.Id,
            Whitelist = change.Whitelist,
            Droppable = change.Droppable,
        };
    }

    private void WgApplyUpgradeToLists(BorgUpgradeComponent upgrade,
        EntityUid module,
        List<string> fixedItems,
        List<BorgUpgradeItemChange> droppableItems)
    {
        var hasFixed = HasComp<ItemBorgModuleComponent>(module);
        var hasDrop = HasComp<DroppableBorgModuleComponent>(module);

        foreach (var remove in WgItemsToRemove(upgrade))
        {
            var id = remove.Id.ToString();
            if (!WgRemoveFirst(fixedItems, id))
                WgRemoveFirst(droppableItems, id);
        }

        foreach (var replacement in WgItemsToReplace(upgrade))
        {
            var from = replacement.From.ToString();
            var to = replacement.To.ToString();
            var fixedIndex = fixedItems.IndexOf(from);
            if (fixedIndex >= 0)
            {
                if (replacement.Droppable == true && hasDrop)
                {
                    fixedItems.RemoveAt(fixedIndex);
                    droppableItems.Add(new BorgUpgradeItemChange
                    {
                        Id = replacement.To,
                        Whitelist = replacement.Whitelist ?? new Content.Shared.Whitelist.EntityWhitelist(),
                        Droppable = true,
                    });
                }
                else
                {
                    fixedItems[fixedIndex] = to;
                }

                continue;
            }

            var dropIndex = droppableItems.FindIndex(item => item.Id.ToString() == from);
            if (dropIndex < 0)
                continue;

            var old = droppableItems[dropIndex];
            if (replacement.Droppable == false && hasFixed)
            {
                droppableItems.RemoveAt(dropIndex);
                fixedItems.Add(to);
            }
            else
            {
                droppableItems[dropIndex] = new BorgUpgradeItemChange
                {
                    Id = replacement.To,
                    Whitelist = replacement.Whitelist ?? old.Whitelist,
                    Droppable = true,
                };
            }
        }

        foreach (var add in WgItemsToAdd(upgrade))
        {
            var id = add.Id.ToString();
            if (!upgrade.AllowDuplicateItems &&
                (fixedItems.Contains(id) || droppableItems.Any(item => item.Id.ToString() == id)))
                continue;

            var wantDroppable = add.Droppable == true || !hasFixed;
            if (wantDroppable && hasDrop)
            {
                droppableItems.Add(new BorgUpgradeItemChange
                {
                    Id = add.Id,
                    Whitelist = add.Whitelist ?? new Content.Shared.Whitelist.EntityWhitelist(),
                    Droppable = true,
                });
            }
            else if (hasFixed)
            {
                fixedItems.Add(id);
            }
        }
    }

    private static bool WgRemoveFirst(List<string> items, string id)
    {
        return items.Remove(id);
    }

    private static bool WgRemoveFirst(List<BorgUpgradeItemChange> items, string id)
    {
        var index = items.FindIndex(item => item.Id.ToString() == id);
        if (index < 0)
            return false;

        items.RemoveAt(index);
        return true;
    }

    private bool WgDroppableEqual(List<DroppableBorgItem> current, List<BorgUpgradeItemChange> desired)
    {
        if (current.Count != desired.Count)
            return false;

        for (var i = 0; i < current.Count; i++)
        {
            if (current[i].Id.ToString() != desired[i].Id.ToString() ||
                !ReferenceEquals(current[i].Whitelist, desired[i].Whitelist))
                return false;
        }

        return true;
    }

    private void WgReconcileFixedContainer(EntityUid module, ItemBorgModuleComponent comp, List<string> desired)
    {
        var container = _container.EnsureContainer<Container>(module, comp.ProvidedContainerId);
        var remaining = desired.GroupBy(id => id).ToDictionary(group => group.Key, group => group.Count());

        foreach (var item in container.ContainedEntities.ToList())
        {
            var proto = WgProtoId(item);
            if (remaining.TryGetValue(proto, out var count) && count > 0)
            {
                remaining[proto] = count - 1;
                continue;
            }

            Del(item);
        }

        foreach (var (proto, count) in remaining)
        {
            for (var i = 0; i < count; i++)
            {
                var spawned = SpawnAttachedTo(proto, Transform(module).Coordinates);
                _container.Insert(spawned, container, force: true);
            }
        }
    }

    private void WgReconcileDroppable(EntityUid chassis, EntityUid module, DroppableBorgModuleComponent comp, List<BorgUpgradeItemChange> desired)
    {
        Entity<DroppableBorgModuleComponent> dropEnt = (module, comp);
        var itemContainer = _container.EnsureContainer<Container>(module, _droppableModules.WgContainerId(dropEnt));
        var placeholderContainer = _container.EnsureContainer<Container>(module, _droppableModules.WgPlaceholderContainerId(dropEnt));
        var remaining = desired.GroupBy(change => change.Id.ToString()).ToDictionary(g => g.Key, g => g.Count());
        var keptItems = new List<EntityUid>();

        foreach (var item in itemContainer.ContainedEntities.ToList())
        {
            if (HasComp<HandPlaceholderComponent>(item))
            {
                // An empty gripper hand is a placeholder, not equipment to replace.
                _placeholder.SetEnabled(item, false);
                if (_container.Remove(item, itemContainer, force: true))
                    _container.Insert(item, placeholderContainer, force: true);
                continue;
            }

            var proto = WgSlotProto(item);
            if (proto != null && remaining.TryGetValue(proto, out var count) && count > 0)
            {
                remaining[proto] = count - 1;
                keptItems.Add(item);
                continue;
            }

            if (_placeholder.WgGetPlaceholder(item) is { } placeholder &&
                placeholder.IsValid() &&
                Exists(placeholder))
            {
                Del(placeholder);
            }

            Del(item);
        }

        var referencedPlaceholders = new HashSet<EntityUid>();
        foreach (var item in keptItems)
        {
            if (_placeholder.WgGetPlaceholder(item) is { } placeholder)
                referencedPlaceholders.Add(placeholder);
        }

        var orphanPlaceholders = placeholderContainer.ContainedEntities
            .Where(placeholder => !referencedPlaceholders.Contains(placeholder))
            .ToList();

        var missing = new List<BorgUpgradeItemChange>();
        foreach (var change in desired)
        {
            var id = change.Id.ToString();
            if (remaining.TryGetValue(id, out var count) && count > 0)
            {
                remaining[id] = count - 1;
                missing.Add(change);
            }
        }

        // A dropped item leaves its placeholder behind as an empty hand. Keep that slot empty instead of
        // deleting the placeholder and spawning a fresh item, which would duplicate the dropped equipment.
        var assigned = new HashSet<BorgUpgradeItemChange>();
        var unmatchedPlaceholders = new List<EntityUid>();
        foreach (var placeholder in orphanPlaceholders)
        {
            var proto = WgSlotProto(placeholder);
            var match = missing.FirstOrDefault(change =>
                !assigned.Contains(change) && change.Id.ToString() == proto);
            if (match == null)
            {
                unmatchedPlaceholders.Add(placeholder);
                continue;
            }

            _placeholder.WgSetPlaceholderDefinition(placeholder, match.Id, match.Whitelist);
            assigned.Add(match);
        }

        foreach (var placeholder in unmatchedPlaceholders)
        {
            var match = missing.FirstOrDefault(change => !assigned.Contains(change));
            if (match == null)
            {
                Del(placeholder);
                continue;
            }

            _placeholder.WgSetPlaceholderDefinition(placeholder, match.Id, match.Whitelist);
            assigned.Add(match);
        }

        var newItems = desired
            .Select(change => _droppableModules.WgMakeItem(change.Id, change.Whitelist))
            .ToList();
        _droppableModules.WgSetItems(dropEnt, newItems);
        _droppableModules.WgRefresh(dropEnt, chassis);
    }

    private string? WgSlotProto(EntityUid item)
    {
        return _placeholder.WgGetPlaceholderPrototype(item) ?? WgProtoId(item);
    }

}
