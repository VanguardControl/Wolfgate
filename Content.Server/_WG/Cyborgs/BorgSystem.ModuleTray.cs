using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.PDA;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    [Dependency] private HandPlaceholderSystem _placeholder = default!;
    [Dependency] private IntrinsicUISystem _wgIntrinsic = default!;
    [Dependency] private ActionBlockerSystem _wgActionBlocker = default!;

    /// <summary>The prefix for the three physical hand containers that implement a cyborg's module slots.</summary>
    public const string WgSlotHandPrefix = "wg-module-slot-";

    private bool _wgUpdatingTray;

    /// <summary>The hand name implementing a module slot.</summary>
    public static string WgSlotHandName(int slot)
    {
        return $"{WgSlotHandPrefix}{slot}";
    }

    /// <summary>
    /// Initializes the SS13-style module tray: installed modules list their tools, and the cyborg selects up to
    /// three of them as active module slots. Every select request is checked on the server against the modules
    /// currently installed in the chassis.
    /// </summary>
    public void InitializeModuleTray()
    {
        SubscribeLocalEvent<BorgChassisComponent, BorgSelectTrayItemBuiMessage>(OnSelectTrayItemMessage);
        SubscribeLocalEvent<BorgChassisComponent, BorgClearTraySlotBuiMessage>(OnClearTraySlotMessage);
        SubscribeLocalEvent<BorgChassisComponent, GetUsedEntityEvent>(WgOnGetUsedEntity,
            after: new[] { typeof(SharedHandsSystem) });
        SubscribeLocalEvent<BorgChassisComponent, UseAttemptEvent>(WgOnUseAttempt);
        SubscribeLocalEvent<BorgChassisComponent, InteractionAttemptEvent>(WgOnInteractionAttempt);
        SubscribeLocalEvent<BorgChassisComponent, DidEquipHandEvent>(WgOnDidEquipHand);
        SubscribeLocalEvent<BorgChassisComponent, DidUnequipHandEvent>(WgOnDidUnequipHand);
        SubscribeLocalEvent<BorgChassisComponent, ActiveHandChangedEvent>(WgOnActiveHandChanged);
        SubscribeLocalEvent<BorgChassisComponent, WgHandPlaceholderSwappedEvent>(WgOnHandPlaceholderSwapped);
        SubscribeLocalEvent<StackComponent, StackCountChangedEvent>(WgOnStackCountChanged);

        CommandBinds.Builder
            .BindBefore(ContentKeyFunctions.Drop, new PointerInputCmdHandler(WgOnDropPressed), typeof(SharedHandsSystem))
            .BindBefore(ContentKeyFunctions.SwapHands, new WgBorgSwapHandler(this, 1), typeof(SharedHandsSystem))
            .BindBefore(ContentKeyFunctions.SwapHandsPrevious, new WgBorgSwapHandler(this, -1), typeof(SharedHandsSystem))
            .Register<BorgSystem>();

        // The module tray and slots are HUD controls, not a separate window.
        SubscribeNetworkEvent<WGBorgHudRequestEvent>((_, args) => WgSendHudState(args.SenderSession));
        SubscribeNetworkEvent<WGBorgHudSelectEvent>(OnHudSelect);
        SubscribeNetworkEvent<WGBorgHudSlotEvent>((ev, args) =>
        {
            if (args.SenderSession.AttachedEntity is { } user && WgIsSs13Mode(user))
                TryActivateTraySlot(user, ev.Slot, user);
        });
        SubscribeNetworkEvent<WGBorgHudStoreEvent>((_, args) =>
        {
            if (args.SenderSession.AttachedEntity is not { } user ||
                !HasComp<BorgChassisComponent>(user) ||
                !WgIsSs13Mode(user))
                return;

            var tray = WgEnsureTray(user);
            var slot = WgGetActiveTraySlot(user, tray);
            if (slot >= 0)
                TryClearTraySlot(user, slot);
        });
        SubscribeNetworkEvent<WGBorgHudPdaEvent>((_, args) =>
        {
            if (args.SenderSession.AttachedEntity is { } user &&
                HasComp<BorgChassisComponent>(user) &&
                WgIsSs13Mode(user))
                _wgIntrinsic.InteractUI(user, PdaUiKey.Key);
        });
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<BorgSystem>();
        base.Shutdown();
    }

    private bool WgOnDropPressed(ICommonSession? session, EntityCoordinates coords, EntityUid entity)
    {
        return session?.AttachedEntity is { } user && WgTryDropActiveSlot(user);
    }

    /// <summary>Swap hands and swap the active module slot together for a cyborg.</summary>
    public bool WgTrySwapHands(EntityUid user, int direction)
    {
        if (!WgIsSs13Mode(user))
            return false;

        if (!TryComp<BorgChassisComponent>(user, out var component) ||
            !TryComp<HandsComponent>(user, out var hands))
            return false;

        if (!_wgActionBlocker.CanInteract(user, null))
            return true;

        var tray = WgEnsureTray(user);
        WgEnsureSlotHands(user, component, tray);
        var count = tray.MaxSlots;
        if (count <= 0)
            return true;

        var current = hands.ActiveHand == null ? -1 : WgSlotFromHandName(hands.ActiveHand.Name);
        var next = current < 0
            ? direction >= 0 ? 0 : count - 1
            : ((current + direction) % count + count) % count;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            _hands.TrySetActiveHand(user, WgSlotHandName(next), hands);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        WgSyncActiveSlot(user, tray, hands);
        RefreshModuleTray(user);
        UpdateUI(user, component);
        return true;
    }

    private sealed class WgBorgSwapHandler : InputCmdHandler
    {
        private readonly BorgSystem _owner;
        private readonly int _direction;

        public WgBorgSwapHandler(BorgSystem owner, int direction)
        {
            _owner = owner;
            _direction = direction;
        }

        public override bool HandleCmdMessage(IEntityManager entManager, ICommonSession? session, IFullInputCmdMessage message)
        {
            if (message.State != BoundKeyState.Down)
                return false;

            if (session?.AttachedEntity is not { } user || !_owner.HasComp<BorgChassisComponent>(user))
                return false;

            return _owner.WgTrySwapHands(user, _direction);
        }
    }

    /// <summary>
    /// Q on a module slot: fixed module items go back into their module instead of being blocked by Unremoveable;
    /// gripper (droppable) items keep their normal drop-to-the-floor behaviour.
    /// </summary>
    public bool WgTryDropActiveSlot(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis))
            return false;

        if (!TryComp<BorgChassisComponent>(chassis, out var component) ||
            !TryComp<HandsComponent>(chassis, out var hands) ||
            hands.ActiveHand is not { } hand ||
            hand.HeldEntity == null)
            return false;

        var slot = WgSlotFromHandName(hand.Name);
        if (slot < 0)
            return false;

        var tray = WgEnsureTray(chassis);
        if (slot >= tray.Slots.Count || tray.SlotModules[slot] == null || tray.SlotDroppable[slot])
            return false;

        return TryClearTraySlot(chassis, slot);
    }

    private void OnHudSelect(WGBorgHudSelectEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            !HasComp<BorgChassisComponent>(user) ||
            !WgIsSs13Mode(user) ||
            !TryGetEntity(ev.Module, out var module))
            return;

        TrySelectTrayItem(user, module.Value, ev.Index, ev.Droppable, null, user);
    }

    private void WgSendHudState(ICommonSession session)
    {
        if (session.AttachedEntity is not { } user ||
            !TryComp<BorgChassisComponent>(user, out var component))
            return;

        if (!WgIsSs13Mode(user))
        {
            RaiseNetworkEvent(new WGBorgHudStateEvent
            {
                Borg = GetNetEntity(user),
                Visible = false,
            }, session);
            return;
        }

        var state = new BorgBuiState(0f, false);
        WgPopulateBorgUi(user, component, state);
        WgPublishHudState(user, state, session);
    }

    private void WgPublishHudState(EntityUid chassis, BorgBuiState state, ICommonSession? target = null)
    {
        if (!WgIsSs13Mode(chassis))
            return;

        var session = target;
        if (session == null &&
            (!_mind.TryGetMind(chassis, out _, out var mind) ||
             !_player.TryGetSessionById(mind.UserId, out session)))
            return;

        var ev = new WGBorgHudStateEvent
        {
            Borg = GetNetEntity(chassis),
            SlotCount = state.TraySlotCount,
            ActiveSlot = state.TrayActiveSlot,
            SlotPrototypes = state.TraySlotPrototypes.ToList(),
            SlotNames = state.TraySlotNames.ToList(),
            SlotAvailable = state.TraySlotAvailable.ToList(),
            SlotStackCounts = state.TraySlotStackCounts.ToList(),
            SlotRefillable = state.TraySlotRefillable.ToList(),
            ModelIcon = WgHudModelIcon(chassis),
            Visible = true,
        };

        foreach (var entry in state.Tray)
        {
            ev.Tray.Add(new WGBorgHudItemState(
                entry.Module,
                entry.Item,
                entry.Index,
                entry.Droppable,
                entry.Active,
                entry.Available,
                entry.StackCount,
                entry.Refillable,
                entry.Name,
                entry.Prototype));
        }

        RaiseNetworkEvent(ev, session);
    }

    private string WgHudModelIcon(EntityUid chassis)
    {
        if (TryComp<BorgSwitchableTypeComponent>(chassis, out var switchable) &&
            switchable.SelectedBorgType is { } selected)
        {
            return selected.Id switch
            {
                "engineering" or "pdvengineer" or "tsfengineer" or "WGViperEngineering" or "xenoborgengineer" => "engineer",
                "mining" => "miner",
                "janitor" => "janitor",
                "medical" or "pdvmedical" or "tsfmedical" or "WGViperMedical" => "medical",
                "service" => "service",
                "generic" => "standard",
                _ => "standard",
            };
        }

        return "standard";
    }

    private int WgGetActiveTraySlot(EntityUid chassis, BorgModuleTrayComponent tray)
    {
        if (TryComp<HandsComponent>(chassis, out var hands) &&
            hands.ActiveHand?.Name is { } name)
        {
            var slot = WgSlotFromHandName(name);
            if (slot >= 0 && slot < tray.Slots.Count)
                return slot;
        }

        return tray.ActiveSlot >= 0 && tray.ActiveSlot < tray.Slots.Count ? tray.ActiveSlot : -1;
    }

    /// <summary>Makes one of the three HUD module slots the active hand.</summary>
    public bool TryActivateTraySlot(EntityUid chassis, int slot, EntityUid? actor = null)
    {
        if (!WgIsSs13Mode(chassis) ||
            _mobState.IsDead(chassis) ||
            !TryComp<BorgChassisComponent>(chassis, out var component) ||
            !TryComp<HandsComponent>(chassis, out var hands))
            return false;

        RefreshModuleTray(chassis);
        var tray = WgEnsureTray(chassis);
        if (slot < 0 || slot >= tray.Slots.Count ||
            tray.SlotModules[slot] == null ||
            !_hands.TryGetHand(chassis, WgSlotHandName(slot), out var hand, hands) ||
            hand == null)
            return false;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            if (hand.HeldEntity == null &&
                tray.SlotModules[slot] is { } module &&
                WgModuleEntryExists(module, tray.SlotDroppable[slot], tray.SlotIndexes[slot]))
            {
                var entry = tray.Entries.FirstOrDefault(e =>
                    e.Module == module &&
                    e.Index == tray.SlotIndexes[slot] &&
                    e.Droppable == tray.SlotDroppable[slot]);
                if (entry?.Item is { } item && Exists(item) && !TerminatingOrDeleted(item))
                    WgMoveItemToSlotHand(chassis, hands, tray, slot, entry, item, bind: false);
            }

            _hands.TrySetActiveHand(chassis, WgSlotHandName(slot), hands);
            tray.ActiveSlot = slot;
            tray.SlotOrder.Remove(slot);
            tray.SlotOrder.Add(slot);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        RefreshModuleTray(chassis);
        UpdateUI(chassis, component);
        return true;
    }

    private BorgModuleTrayComponent WgEnsureTray(EntityUid chassis)
    {
        var tray = EnsureComp<BorgModuleTrayComponent>(chassis);
        if (tray.MaxSlots <= 0)
            tray.MaxSlots = 3;

        WgResizeList(tray.Slots, tray.MaxSlots, (EntityUid?) null);
        WgResizeList(tray.SlotModules, tray.MaxSlots, (EntityUid?) null);
        WgResizeList(tray.SlotIndexes, tray.MaxSlots, -1);
        WgResizeList(tray.SlotDroppable, tray.MaxSlots, false);

        tray.ActiveSlot = tray.ActiveSlot >= 0 && tray.ActiveSlot < tray.MaxSlots ? tray.ActiveSlot : -1;
        tray.SlotOrder.RemoveAll(slot => slot < 0 || slot >= tray.Slots.Count);
        return tray;
    }

    private static void WgResizeList<T>(List<T> list, int count, T defaultValue)
    {
        while (list.Count < count)
            list.Add(defaultValue);

        while (list.Count > count)
            list.RemoveAt(list.Count - 1);
    }

    private void WgEnsureSlotHands(EntityUid chassis, BorgChassisComponent? component = null, BorgModuleTrayComponent? tray = null)
    {
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return;

        if (!Resolve(chassis, ref component, false))
            return;

        tray ??= WgEnsureTray(chassis);
        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            if (hands.Hands.Keys.Any(name => !name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal)))
                WgCleanupLegacyHands(chassis, component, hands);

            for (var i = 0; i < tray.MaxSlots; i++)
            {
                var handName = WgSlotHandName(i);
                if (_hands.TryGetHand(chassis, handName, out _, hands))
                    continue;

                // All three slot hands share a location so their sorted order matches slot 0, 1, 2 for swap-hands.
                _hands.AddHand(chassis, handName, HandLocation.Middle, hands);
            }

            if (hands.ActiveHand == null)
            {
                var active = -1;
                for (var i = 0; i < tray.MaxSlots; i++)
                {
                    if (tray.Slots[i] != null)
                    {
                        active = i;
                        break;
                    }
                }

                if (active < 0)
                    active = 0;

                _hands.TrySetActiveHand(chassis, WgSlotHandName(active), hands);
            }
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }
    }

    /// <summary>
    /// Moves items out of the old per-module hands of a saved cyborg and removes those hands.
    /// </summary>
    private void WgCleanupLegacyHands(EntityUid chassis, BorgChassisComponent component, HandsComponent hands)
    {
        if (component.ModuleContainer == null)
            return;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            foreach (var hand in _hands.EnumerateHands(chassis, hands)
                         .Where(h => !h.Name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
                         .ToList())
            {
                if (hand.HeldEntity is { } item && Exists(item) && !TerminatingOrDeleted(item))
                    WgStowMigrationItem(chassis, hands, hand, item);

                _hands.RemoveHand(chassis, hand.Name, hands);
            }

            foreach (var module in component.ModuleContainer.ContainedEntities)
            {
                if (TryComp<ItemBorgModuleComponent>(module, out var itemComp))
                {
                    itemComp.ProvidedItems.Clear();
                    itemComp.HandCounter = 0;
                }
            }
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }
    }

    private void WgStowMigrationItem(EntityUid chassis, HandsComponent hands, Hand hand, EntityUid item)
    {
        if (!TryComp<BorgChassisComponent>(chassis, out var component) || component.ModuleContainer == null)
            return;

        EntityUid? foundModule = _placeholder.WgGetPlaceholderSource(item);
        if (foundModule is not { } module || !component.ModuleContainer.Contains(module))
        {
            foreach (var candidate in component.ModuleContainer.ContainedEntities)
            {
                if (TryComp<ItemBorgModuleComponent>(candidate, out var itemComp) &&
                    itemComp.ProvidedItems.Values.Contains(item))
                {
                    module = candidate;
                    foundModule = candidate;
                    break;
                }

                if (hand.Name.StartsWith($"{candidate}-item", StringComparison.Ordinal) ||
                    hand.Name.StartsWith($"nf-{candidate}-item-", StringComparison.Ordinal))
                {
                    module = candidate;
                    foundModule = candidate;
                    break;
                }
            }
        }

        if (foundModule is not { } source || !Exists(source) || TerminatingOrDeleted(source))
        {
            // A stray item with no module: let the engine drop it rather than leave an orphaned legacy hand.
            if (TryDropUnknownLegacyItem(chassis, hands, hand, item))
                return;
            return;
        }

        var droppable = _placeholder.WgGetPlaceholderSource(item) == source ||
                        hand.Name.StartsWith($"nf-{source}-item-", StringComparison.Ordinal);

        BaseContainer? target = null;
        if (droppable && TryComp<DroppableBorgModuleComponent>(source, out var dropComp))
        {
            _placeholder.SetEnabled(item, false);
            target = _container.EnsureContainer<Container>(source, dropComp.ContainerId);
        }
        else if (TryComp<ItemBorgModuleComponent>(source, out var fixedComp))
        {
            RemComp<UnremoveableComponent>(item);
            target = _container.EnsureContainer<Container>(source, fixedComp.ProvidedContainerId);
        }

        if (target == null)
            return;

        if (_container.Remove(item, hand.Container!, force: true))
            _container.Insert(item, target, force: true);
    }

    private bool TryDropUnknownLegacyItem(EntityUid chassis, HandsComponent hands, Hand hand, EntityUid item)
    {
        RemComp<UnremoveableComponent>(item);
        if (hand.Container == null)
            return false;

        if (!_container.Remove(item, hand.Container, force: true))
            return false;

        _container.AttachParentToContainerOrGrid((item, Transform(item)));
        return true;
    }

    /// <summary>Rebuilds the tray entries from the modules installed in the chassis.</summary>
    public void RefreshModuleTray(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis) || !TryComp<BorgChassisComponent>(chassis, out var component))
            return;

        var tray = WgEnsureTray(chassis);
        var oldByKey = new Dictionary<(EntityUid Module, int Index, bool Droppable), EntityUid>();
        foreach (var entry in tray.Entries)
        {
            if (entry.Item is { } item && Exists(item) && !TerminatingOrDeleted(item))
                oldByKey[(entry.Module, entry.Index, entry.Droppable)] = item;
        }

        WgSyncSlotsFromHands(chassis, component, tray);

        tray.Entries.Clear();
        if (component.ModuleContainer == null)
        {
            WgPruneTraySlots(chassis, tray);
            return;
        }

        var claimed = new HashSet<EntityUid>();
        var fixedPrototypes = new HashSet<string>();

        foreach (var module in component.ModuleContainer.ContainedEntities.ToList())
        {
            if (!TryComp<BorgModuleComponent>(module, out var moduleComp) ||
                !moduleComp.Installed ||
                moduleComp.InstalledEntity != chassis)
                continue;

            if (TryComp<ItemBorgModuleComponent>(module, out var itemComp))
            {
                WgEnsureFixedItems(chassis, module, itemComp);
                for (var i = 0; i < itemComp.Items.Count; i++)
                {
                    var proto = itemComp.Items[i];
                    // Several modules ship the same tool (the tool and cable modules both have wirecutters).
                    if (!fixedPrototypes.Add(proto))
                        continue;

                    tray.Entries.Add(new BorgTrayItemEntry
                    {
                        Module = module,
                        Index = i,
                        Droppable = false,
                        Prototype = proto,
                        Name = WgItemName(proto),
                        ModuleId = itemComp.ModuleId,
                        Item = WgFindFixedTrayItem(chassis, tray, module, itemComp, i, proto, oldByKey, claimed),
                    });
                }
            }

            if (TryComp<DroppableBorgModuleComponent>(module, out var dropComp))
            {
                Entity<DroppableBorgModuleComponent> dropEnt = (module, dropComp);
                // Safe with equipped items too: WgTopUp counts the items currently in the chassis hands.
                _droppableModules.WgRefresh(dropEnt, chassis);
                var dropItems = _droppableModules.WgGetItems(module);
                var dropModuleId = _droppableModules.WgModuleId(dropEnt);
                for (var i = 0; i < dropItems.Count; i++)
                {
                    var proto = dropItems[i].Id.ToString();
                    tray.Entries.Add(new BorgTrayItemEntry
                    {
                        Module = module,
                        Index = i,
                        Droppable = true,
                        Prototype = proto,
                        Name = WgItemName(proto),
                        ModuleId = dropModuleId,
                        Item = WgFindDroppableTrayItem(chassis, tray, module, dropComp, i, proto, oldByKey, claimed),
                    });
                }
            }
        }

        WgPruneTraySlots(chassis, tray);
    }

    private void WgSyncSlotsFromHands(EntityUid chassis, BorgChassisComponent component, BorgModuleTrayComponent tray)
    {
        TryComp<HandsComponent>(chassis, out var hands);
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            var module = tray.SlotModules[i];
            if (module == null)
            {
                tray.Slots[i] = null;
                tray.SlotIndexes[i] = -1;
                tray.SlotDroppable[i] = false;
                continue;
            }

            if (TerminatingOrDeleted(module.Value) ||
                !WgModuleInstalled(chassis, module.Value, component) ||
                !WgModuleEntryExists(module.Value, tray.SlotDroppable[i], tray.SlotIndexes[i]))
            {
                WgClearSlotInternal(chassis, tray, i);
                continue;
            }

            EntityUid? held = null;
            if (hands != null && _hands.TryGetHand(chassis, WgSlotHandName(i), out var hand, hands))
                held = hand?.HeldEntity;

            if (held is { } h && Exists(h) && !TerminatingOrDeleted(h))
            {
                tray.Slots[i] = h;
            }
            else
            {
                tray.Slots[i] = null;
                if (!tray.SlotDroppable[i])
                {
                    tray.SlotModules[i] = null;
                    tray.SlotIndexes[i] = -1;
                    tray.SlotDroppable[i] = false;
                }
            }
        }

        WgSyncActiveSlot(chassis, tray, hands);
    }

    private void WgSyncActiveSlot(EntityUid chassis, BorgModuleTrayComponent tray, HandsComponent? hands = null)
    {
        if (hands == null && !TryComp(chassis, out hands))
            return;

        var active = hands.ActiveHand?.Name;
        if (active != null && active.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal) &&
            int.TryParse(active.AsSpan(WgSlotHandPrefix.Length), out var slot) &&
            slot >= 0 && slot < tray.Slots.Count)
        {
            tray.ActiveSlot = slot;
            return;
        }

        if (tray.ActiveSlot < 0 || tray.ActiveSlot >= tray.Slots.Count ||
            tray.SlotModules[tray.ActiveSlot] == null)
            tray.ActiveSlot = -1;
    }

    private void WgEnsureFixedItems(EntityUid chassis, EntityUid module, ItemBorgModuleComponent comp)
    {
        if (TerminatingOrDeleted(module))
            return;

        var container = _container.EnsureContainer<Container>(module, comp.ProvidedContainerId);
        comp.ProvidedContainer = container;
        if (!comp.ItemsCreated)
        {
            foreach (var proto in comp.Items)
            {
                var item = SpawnAttachedTo(proto, Transform(module).Coordinates);
                _container.Insert(item, container, force: true);
            }

            comp.ItemsCreated = true;
            return;
        }

        if (WgModuleHoldsFixedSlotItem(chassis, module))
            return;

        WgReplaceOldItems(chassis, module, comp);
    }

    private bool WgModuleHoldsFixedSlotItem(EntityUid chassis, EntityUid module)
    {
        if (!TryComp<BorgModuleTrayComponent>(chassis, out var tray))
            return false;

        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] == module &&
                !tray.SlotDroppable[i] &&
                tray.Slots[i] is { Valid: true } slot &&
                Exists(slot) &&
                !TerminatingOrDeleted(slot))
                return true;
        }

        return false;
    }

    private string WgItemName(string prototype)
    {
        if (_prototypeManager.TryIndex<EntityPrototype>(prototype, out var proto) &&
            !string.IsNullOrEmpty(proto.Name))
        {
            return Loc.GetString(proto.Name);
        }

        return prototype;
    }

    private EntityUid? WgFindSlotItemForEntry(BorgModuleTrayComponent tray, EntityUid module, int index, bool droppable)
    {
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] == module &&
                tray.SlotIndexes[i] == index &&
                tray.SlotDroppable[i] == droppable &&
                tray.Slots[i] is { } held &&
                Exists(held) &&
                !TerminatingOrDeleted(held))
                return held;
        }

        return null;
    }

    private EntityUid? WgFindFixedTrayItem(EntityUid chassis,
        BorgModuleTrayComponent tray,
        EntityUid module,
        ItemBorgModuleComponent comp,
        int index,
        string proto,
        Dictionary<(EntityUid Module, int Index, bool Droppable), EntityUid> oldByKey,
        HashSet<EntityUid> claimed)
    {
        var bound = WgFindSlotItemForEntry(tray, module, index, droppable: false);
        if (bound is { } boundItem && claimed.Add(boundItem))
            return boundItem;

        if (oldByKey.TryGetValue((module, index, false), out var old) &&
            Exists(old) &&
            !TerminatingOrDeleted(old) &&
            !claimed.Contains(old) &&
            WgProtoId(old) == proto &&
            WgTrayItemLocatedInModuleOrSlot(chassis, old, module))
        {
            claimed.Add(old);
            return old;
        }

        if (_container.TryGetContainer(module, comp.ProvidedContainerId, out var container))
        {
            foreach (var item in container.ContainedEntities)
            {
                if (!claimed.Contains(item) && WgProtoId(item) == proto)
                {
                    claimed.Add(item);
                    return item;
                }
            }
        }

        if (TryComp<HandsComponent>(chassis, out var hands))
        {
            foreach (var hand in hands.Hands.Values)
            {
                if (hand.HeldEntity is not { } held ||
                    claimed.Contains(held) ||
                    TerminatingOrDeleted(held) ||
                    !hand.Name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
                    continue;

                if (WgProtoId(held) == proto)
                {
                    claimed.Add(held);
                    return held;
                }
            }
        }

        return null;
    }

    private EntityUid? WgFindDroppableTrayItem(EntityUid chassis,
        BorgModuleTrayComponent tray,
        EntityUid module,
        DroppableBorgModuleComponent comp,
        int index,
        string proto,
        Dictionary<(EntityUid Module, int Index, bool Droppable), EntityUid> oldByKey,
        HashSet<EntityUid> claimed)
    {
        var bound = WgFindSlotItemForEntry(tray, module, index, droppable: true);
        if (bound is { } boundItem && !claimed.Contains(boundItem))
        {
            claimed.Add(boundItem);
            return boundItem;
        }

        if (oldByKey.TryGetValue((module, index, true), out var old) &&
            Exists(old) &&
            !TerminatingOrDeleted(old) &&
            !claimed.Contains(old) &&
            WgBelongsToDroppableEntry(old, proto) &&
            WgTrayItemLocatedInModuleOrSlot(chassis, old, module))
        {
            claimed.Add(old);
            return old;
        }

        if (_container.TryGetContainer(module, comp.ContainerId, out var items))
        {
            foreach (var item in items.ContainedEntities)
            {
                if (!claimed.Contains(item) &&
                    WgBelongsToDroppableEntry(item, proto))
                {
                    claimed.Add(item);
                    return item;
                }
            }
        }

        if (_container.TryGetContainer(module, comp.PlaceholderContainerId, out var placeholders))
        {
            foreach (var item in placeholders.ContainedEntities)
            {
                if (!claimed.Contains(item) &&
                    WgBelongsToDroppableEntry(item, proto))
                {
                    claimed.Add(item);
                    return item;
                }
            }
        }

        if (TryComp<HandsComponent>(chassis, out var hands))
        {
            foreach (var hand in hands.Hands.Values)
            {
                if (hand.HeldEntity is not { } held ||
                    claimed.Contains(held) ||
                    TerminatingOrDeleted(held) ||
                    !hand.Name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
                    continue;

                if (WgBelongsToDroppableEntry(held, proto))
                {
                    claimed.Add(held);
                    return held;
                }
            }
        }

        return null;
    }

    private bool WgBelongsToDroppableEntry(EntityUid item, string proto)
    {
        var placeholderProto = _placeholder.WgGetPlaceholderPrototype(item);
        if (placeholderProto != null)
            return placeholderProto == proto;

        return WgProtoId(item) == proto;
    }

    private bool WgTrayItemLocatedInModuleOrSlot(EntityUid chassis, EntityUid item, EntityUid module)
    {
        if (TryComp<HandsComponent>(chassis, out var hands) &&
            _hands.IsHolding(chassis, item, out var hand, hands) &&
            WgSlotFromHandName(hand.Name) >= 0)
            return true;

        return _container.TryGetContainingContainer(item, out var container) && container.Owner == module;
    }

    private bool WgTrayEntrySelectable(EntityUid chassis, BorgTrayItemEntry entry)
    {
        if (!WgModuleInstalled(chassis, entry.Module))
            return false;

        if (entry.Item is not { } item || !Exists(item) || TerminatingOrDeleted(item))
            return false;

        return WgTrayItemLocatedInModuleOrSlot(chassis, item, entry.Module);
    }

    private bool WgTrayEntryAvailable(EntityUid chassis, BorgTrayItemEntry entry)
    {
        return WgTrayEntrySelectable(chassis, entry) &&
               entry.Item is { } item &&
               !HasComp<HandPlaceholderComponent>(item);
    }

    private string WgProtoId(EntityUid uid)
    {
        return MetaData(uid).EntityPrototype?.ID ?? string.Empty;
    }

    private void WgPruneTraySlots(EntityUid chassis, BorgModuleTrayComponent tray)
    {
        TryComp<HandsComponent>(chassis, out var hands);
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            var module = tray.SlotModules[i];
            if (module == null)
            {
                tray.Slots[i] = null;
                tray.SlotIndexes[i] = -1;
                tray.SlotDroppable[i] = false;
                continue;
            }

            if (TerminatingOrDeleted(module.Value) ||
                !WgModuleInstalled(chassis, module.Value) ||
                !WgModuleEntryExists(module.Value, tray.SlotDroppable[i], tray.SlotIndexes[i]))
            {
                WgClearSlotInternal(chassis, tray, i);
                continue;
            }

            EntityUid? held = null;
            if (hands != null && _hands.TryGetHand(chassis, WgSlotHandName(i), out var hand, hands))
                held = hand?.HeldEntity;

            if (held is { } h && Exists(h) && !TerminatingOrDeleted(h))
            {
                tray.Slots[i] = h;
            }
            else
            {
                tray.Slots[i] = null;
                if (!tray.SlotDroppable[i])
                {
                    tray.SlotModules[i] = null;
                    tray.SlotIndexes[i] = -1;
                    tray.SlotDroppable[i] = false;
                }
            }
        }

        tray.SlotOrder.RemoveAll(slot => slot < 0 || slot >= tray.Slots.Count || tray.SlotModules[slot] == null);
        WgSyncActiveSlot(chassis, tray, hands);
    }

    /// <summary>Whether an item is still provided by a module currently installed in the cyborg.</summary>
    public bool WgIsProvidedItemAvailable(EntityUid chassis, EntityUid item)
    {
        if (!TryComp<BorgChassisComponent>(chassis, out var chassisComp) ||
            chassisComp.ModuleContainer == null ||
            TerminatingOrDeleted(item))
            return false;

        var tray = WgEnsureTray(chassis);

        if (TryComp<HandsComponent>(chassis, out var hands) &&
            _hands.IsHolding(chassis, item, out var hand, hands))
        {
            var slot = WgSlotFromHandName(hand.Name);
            if (slot >= 0 && slot < tray.Slots.Count)
            {
                var module = tray.SlotModules[slot];
                if (module == null ||
                    TerminatingOrDeleted(module.Value) ||
                    !WgModuleInstalled(chassis, module.Value, chassisComp) ||
                    !WgModuleEntryExists(module.Value, tray.SlotDroppable[slot], tray.SlotIndexes[slot]))
                    return false;

                if (tray.SlotDroppable[slot])
                    return true;

                var proto = WgModuleEntryPrototype(module.Value, false, tray.SlotIndexes[slot]);
                return proto != null && WgProtoId(item) == proto;
            }

            // Legacy hand names from a save: only accept items that still belong to an installed module.
            if (WgLegacyHandBelongsToModule(chassis, chassisComp, hand.Name, item))
                return true;

            return false;
        }

        foreach (var module in chassisComp.ModuleContainer.ContainedEntities)
        {
            if (!WgModuleInstalled(chassis, module, chassisComp))
                continue;

            if (TryComp<ItemBorgModuleComponent>(module, out var itemComp) &&
                itemComp.ProvidedContainer != null &&
                _container.TryGetContainer(module, itemComp.ProvidedContainerId, out var provided) &&
                provided.Contains(item))
                return true;

            if (TryComp<DroppableBorgModuleComponent>(module, out var dropComp))
            {
                Entity<DroppableBorgModuleComponent> dropEnt = (module, dropComp);
                if (_container.TryGetContainer(module, _droppableModules.WgContainerId(dropEnt), out var droppable) &&
                    droppable.Contains(item))
                    return true;

                if (_container.TryGetContainer(module, _droppableModules.WgPlaceholderContainerId(dropEnt), out var placeholders) &&
                    placeholders.Contains(item))
                    return true;
            }
        }

        foreach (var entry in tray.Entries)
        {
            if (entry.Item == item && WgModuleInstalled(chassis, entry.Module, chassisComp))
                return true;
        }

        return false;
    }

    private int WgSlotFromHandName(string handName)
    {
        if (!handName.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
            return -1;

        return int.TryParse(handName.AsSpan(WgSlotHandPrefix.Length), out var slot) ? slot : -1;
    }

    private bool WgLegacyHandBelongsToModule(EntityUid chassis,
        BorgChassisComponent chassisComp,
        string handName,
        EntityUid item)
    {
        foreach (var module in chassisComp.ModuleContainer.ContainedEntities)
        {
            if (!WgModuleInstalled(chassis, module, chassisComp))
                continue;

            if (TryComp<ItemBorgModuleComponent>(module, out var itemComp) &&
                itemComp.ProvidedItems.Values.Contains(item))
                return true;

            if (handName.StartsWith($"{module}-item", StringComparison.Ordinal) ||
                handName.StartsWith($"nf-{module}-item-", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private bool WgModuleInstalled(EntityUid chassis, EntityUid module, BorgChassisComponent? chassisComp = null)
    {
        if (!Resolve(chassis, ref chassisComp, false) || chassisComp.ModuleContainer == null)
            return false;

        if (!chassisComp.ModuleContainer.Contains(module))
            return false;

        return TryComp<BorgModuleComponent>(module, out var moduleComp) &&
               moduleComp.Installed &&
               moduleComp.InstalledEntity == chassis;
    }

    private bool WgModuleEntryExists(EntityUid module, bool droppable, int index)
    {
        if (index < 0)
            return false;

        if (droppable)
            return HasComp<DroppableBorgModuleComponent>(module) && index < _droppableModules.WgGetItems(module).Count;

        return TryComp<ItemBorgModuleComponent>(module, out var item) && index < item.Items.Count;
    }

    private string? WgModuleEntryPrototype(EntityUid module, bool droppable, int index)
    {
        if (index < 0)
            return null;

        if (droppable)
        {
            if (HasComp<DroppableBorgModuleComponent>(module))
            {
                var items = _droppableModules.WgGetItems(module);
                if (index < items.Count)
                    return items[index].Id.ToString();
            }

            return null;
        }

        if (TryComp<ItemBorgModuleComponent>(module, out var item) && index < item.Items.Count)
            return item.Items[index];
        return null;
    }

    private bool WgFindTrayEntry(EntityUid chassis,
        EntityUid module,
        int index,
        bool droppable,
        out BorgTrayItemEntry? entry)
    {
        entry = null;
        if (!TryComp<BorgChassisComponent>(chassis, out var component) ||
            component.ModuleContainer == null ||
            !component.ModuleContainer.Contains(module) ||
            !TryComp<BorgModuleComponent>(module, out var moduleComp) ||
            !moduleComp.Installed ||
            moduleComp.InstalledEntity != chassis)
            return false;

        RefreshModuleTray(chassis);
        entry = WgEnsureTray(chassis).Entries.FirstOrDefault(e =>
            e.Module == module && e.Index == index && e.Droppable == droppable);
        return entry != null;
    }

    private bool WgFindTrayEntryByItem(EntityUid chassis, EntityUid item, out BorgTrayItemEntry? entry)
    {
        entry = null;
        RefreshModuleTray(chassis);
        entry = WgEnsureTray(chassis).Entries.FirstOrDefault(e => e.Item == item);
        if (entry == null)
            return false;

        return WgModuleInstalled(chassis, entry.Module);
    }

    private int WgFindSlotForEntry(BorgModuleTrayComponent tray, EntityUid module, int index, bool droppable)
    {
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] == module &&
                tray.SlotIndexes[i] == index &&
                tray.SlotDroppable[i] == droppable)
                return i;
        }

        return -1;
    }

    private int WgFirstFreeSlot(BorgModuleTrayComponent tray)
    {
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] == null)
                return i;
        }

        return -1;
    }

    /// <summary>Selects a tray entry from a module as the active hand, validating that the module is still installed.</summary>
    public bool TrySelectTrayItem(EntityUid chassis,
        EntityUid module,
        int index,
        bool droppable,
        EntityUid? item = null,
        EntityUid? actor = null)
    {
        if (!WgIsSs13Mode(chassis) || _mobState.IsDead(chassis))
            return false;

        if (!TryComp<BorgChassisComponent>(chassis, out var component))
            return false;

        var tray = WgEnsureTray(chassis);
        WgEnsureSlotHands(chassis, component, tray);

        if (!WgFindTrayEntry(chassis, module, index, droppable, out var entry) || entry == null)
        {
            UpdateUI(chassis, component);
            return false;
        }

        tray = WgEnsureTray(chassis);
        if (!WgModuleInstalled(chassis, module, component))
            return false;

        if (!WgTrayEntrySelectable(chassis, entry))
        {
            UpdateUI(chassis, component);
            return false;
        }

        if (!TryComp<HandsComponent>(chassis, out var hands))
            return false;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            var boundSlot = WgFindSlotForEntry(tray, module, index, droppable);
            if (boundSlot >= 0)
            {
                var handName = WgSlotHandName(boundSlot);
                if (_hands.TryGetHand(chassis, handName, out var boundHand, hands) &&
                    boundHand?.HeldEntity == null &&
                    entry.Item is { } stored &&
                    Exists(stored) &&
                    !TerminatingOrDeleted(stored) &&
                    !WgMoveItemToSlotHand(chassis, hands, tray, boundSlot, entry, stored, bind: false))
                    return false;

                _hands.TrySetActiveHand(chassis, handName, hands);
                WgSetSelectedModule(chassis, component, module);
                tray.ActiveSlot = boundSlot;
                tray.SlotOrder.Remove(boundSlot);
                tray.SlotOrder.Add(boundSlot);
            }
            else
            {
                var slot = WgFirstFreeSlot(tray);
                if (slot < 0)
                {
                    if (actor is { } popupUser)
                        Popup.PopupEntity(Loc.GetString("wg-borg-tray-full"), chassis, popupUser);
                    return false;
                }

                var target = entry.Item;
                if (target is not { } itemUid || !Exists(itemUid) || TerminatingOrDeleted(itemUid))
                {
                    _wgUpdatingTray = oldFlag;
                    RefreshModuleTray(chassis);
                    _wgUpdatingTray = true;
                    entry = WgEnsureTray(chassis).Entries.FirstOrDefault(e =>
                        e.Module == module && e.Index == index && e.Droppable == droppable);
                    target = entry?.Item;
                }

                if (target is not { } validItem || !Exists(validItem) || TerminatingOrDeleted(validItem))
                    return false;

                if (!WgMoveItemToSlotHand(chassis, hands, tray, slot, entry!, validItem, bind: true))
                    return false;

                WgSetSelectedModule(chassis, component, module);
            }
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        RefreshModuleTray(chassis);
        UpdateUI(chassis, component);
        return true;
    }

    /// <summary>Selects a tray entry by its current item entity.</summary>
    public bool TrySelectTrayItem(EntityUid chassis, EntityUid item, EntityUid? actor = null)
    {
        if (!WgIsSs13Mode(chassis) || _mobState.IsDead(chassis))
            return false;

        if (!WgFindTrayEntryByItem(chassis, item, out var entry) || entry == null)
            return false;

        return TrySelectTrayItem(chassis, entry.Module, entry.Index, entry.Droppable, item, actor);
    }

    /// <summary>Alias for <see cref="TrySelectTrayItem(EntityUid, EntityUid, EntityUid?)"/>.</summary>
    public bool SelectTrayItem(EntityUid chassis, EntityUid item, EntityUid? actor = null)
    {
        return TrySelectTrayItem(chassis, item, actor);
    }

    private void WgSetSelectedModule(EntityUid chassis, BorgChassisComponent component, EntityUid module)
    {
        if (component.SelectedModule == module)
            return;

        component.SelectedModule = module;
        Dirty(chassis, component);
    }

    private bool WgMoveItemToSlotHand(EntityUid chassis,
        HandsComponent hands,
        BorgModuleTrayComponent tray,
        int slot,
        BorgTrayItemEntry entry,
        EntityUid item,
        bool bind)
    {
        var handName = WgSlotHandName(slot);
        if (!_hands.TryGetHand(chassis, handName, out var hand, hands) || hand == null || hand.HeldEntity != null)
            return false;

        if (entry.Droppable)
            _placeholder.SetEnabled(item, false);

        if (_container.TryGetContainingContainer(item, out var fromContainer))
        {
            if (!_container.Remove(item, fromContainer, force: true))
                return false;
        }

        _hands.DoPickup(chassis, hand, item, hands, log: false);
        if (hand.HeldEntity != item)
            return false;

        if (!entry.Droppable && HasComp<ItemBorgModuleComponent>(entry.Module))
            EnsureComp<UnremoveableComponent>(item);

        if (entry.Droppable)
            _placeholder.SetEnabled(item, true);

        if (bind)
        {
            tray.Slots[slot] = item;
            tray.SlotModules[slot] = entry.Module;
            tray.SlotIndexes[slot] = entry.Index;
            tray.SlotDroppable[slot] = entry.Droppable;
            tray.ActiveSlot = slot;
            tray.SlotOrder.Remove(slot);
            tray.SlotOrder.Add(slot);
        }

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            _hands.TrySetActiveHand(chassis, handName, hands);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        return true;
    }

    /// <summary>The tray entries currently provided by installed modules.</summary>
    public IReadOnlyList<BorgTrayItemEntry> GetTrayItems(EntityUid chassis)
    {
        if (!WgIsSs13Mode(chassis))
            return Array.Empty<BorgTrayItemEntry>();

        RefreshModuleTray(chassis);
        return WgEnsureTray(chassis).Entries;
    }

    /// <summary>Finds the tray entry for an item, if it is still provided by an installed module.</summary>
    public bool TryGetTrayItem(EntityUid chassis, EntityUid item, out BorgTrayItemEntry? entry)
    {
        return WgFindTrayEntryByItem(chassis, item, out entry);
    }

    /// <summary>Clears one of the three module slots, stowing its item back in its module.</summary>
    public bool TryClearTraySlot(EntityUid chassis, int slot)
    {
        if (!WgIsSs13Mode(chassis) ||
            !TryComp<BorgChassisComponent>(chassis, out var component))
            return false;

        var tray = WgEnsureTray(chassis);
        if (slot < 0 || slot >= tray.Slots.Count)
            return false;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            WgClearSlotInternal(chassis, tray, slot);

            if (TryComp<HandsComponent>(chassis, out var hands) && tray.ActiveSlot == -1)
                _hands.TrySetActiveHand(chassis, null, hands);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        tray.ActiveSlot = -1;
        if (TryComp<HandsComponent>(chassis, out var handsAfter))
        {
            var activeName = handsAfter.ActiveHand?.Name;
            if (activeName == null || activeName == WgSlotHandName(slot))
                WgSyncActiveSlot(chassis, tray, handsAfter);
        }

        RefreshModuleTray(chassis);
        UpdateUI(chassis, component);
        return true;
    }

    private void WgClearSlotInternal(EntityUid chassis, BorgModuleTrayComponent tray, int slot)
    {
        if (slot < 0 || slot >= tray.Slots.Count)
            return;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            var module = tray.SlotModules[slot];
            var index = tray.SlotIndexes[slot];
            var droppable = tray.SlotDroppable[slot];

            if (TryComp<HandsComponent>(chassis, out var hands) &&
                _hands.TryGetHand(chassis, WgSlotHandName(slot), out var hand, hands) &&
                hand != null &&
                hand.HeldEntity is { } item &&
                Exists(item) &&
                !TerminatingOrDeleted(item))
            {
                if (module is { } source && !TerminatingOrDeleted(source))
                    WgStowItem(chassis, hands, hand, item, source, index, droppable);
                else
                    WgDiscardSlotItem(chassis, hands, hand, item);
            }

            tray.Slots[slot] = null;
            tray.SlotModules[slot] = null;
            tray.SlotIndexes[slot] = -1;
            tray.SlotDroppable[slot] = false;
            tray.SlotOrder.Remove(slot);
            if (tray.ActiveSlot == slot)
                tray.ActiveSlot = -1;
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }
    }

    private void WgStowItem(EntityUid chassis,
        HandsComponent hands,
        Hand hand,
        EntityUid item,
        EntityUid module,
        int index,
        bool droppable)
    {
        if (!Exists(module) || TerminatingOrDeleted(module))
        {
            WgDiscardSlotItem(chassis, hands, hand, item);
            return;
        }

        BaseContainer? target = null;
        if (droppable && HasComp<HandPlaceholderComponent>(item) &&
            TryComp<DroppableBorgModuleComponent>(module, out var dropCompEmpty))
        {
            _placeholder.SetEnabled(item, false);
            target = _container.EnsureContainer<Container>(module, dropCompEmpty.PlaceholderContainerId);
        }
        else if (droppable && TryComp<DroppableBorgModuleComponent>(module, out var dropComp))
        {
            _placeholder.SetEnabled(item, false);
            target = _container.EnsureContainer<Container>(module, dropComp.ContainerId);
        }
        else if (TryComp<ItemBorgModuleComponent>(module, out var fixedComp))
        {
            RemComp<UnremoveableComponent>(item);
            target = _container.EnsureContainer<Container>(module, fixedComp.ProvidedContainerId);
        }
        else if (droppable && TryComp<ItemBorgModuleComponent>(module, out _))
        {
            _placeholder.SetEnabled(item, false);
            target = _container.EnsureContainer<Container>(module, "provided_container");
        }

        if (target == null)
        {
            WgDiscardSlotItem(chassis, hands, hand, item);
            return;
        }

        if (!_container.Remove(item, hand.Container!, force: true))
            return;

        _container.Insert(item, target, force: true);
    }

    private void WgDiscardSlotItem(EntityUid chassis, HandsComponent hands, Hand hand, EntityUid item)
    {
        if (hand.Container != null && hand.Container.Contains(item))
        {
            RemComp<UnremoveableComponent>(item);
            if (_container.Remove(item, hand.Container, force: true))
            {
                if (Exists(chassis))
                    _container.AttachParentToContainerOrGrid((item, Transform(item)));
            }
        }
        else
        {
            RemComp<UnremoveableComponent>(item);
        }
    }

    /// <summary>Clears and stows every slot supplied by a module.</summary>
    private void WgClearSlotsForModule(EntityUid chassis, EntityUid module)
    {
        var tray = WgEnsureTray(chassis);
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] == module)
                WgClearSlotInternal(chassis, tray, i);
        }
    }

    /// <summary>Called when an item module is selected: its items are created and kept stowed until slotted.</summary>
    private void WgOnItemModuleSelected(EntityUid chassis, EntityUid module, ItemBorgModuleComponent component)
    {
        if (!WgIsSs13Mode(chassis) || TerminatingOrDeleted(chassis) || TerminatingOrDeleted(module))
            return;

        WgEnsureFixedItems(chassis, module, component);
        RefreshModuleTray(chassis);
        if (TryComp<BorgChassisComponent>(chassis, out var chassisComp))
            UpdateUI(chassis, chassisComp);
    }

    /// <summary>Called when an item module is unselected or removed: its slotted items are stowed or released.</summary>
    private void WgOnItemModuleUnselected(EntityUid chassis, EntityUid module, ItemBorgModuleComponent component)
    {
        if (!WgIsSs13Mode(chassis) || TerminatingOrDeleted(chassis))
            return;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            WgClearSlotsForModule(chassis, module);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        RefreshModuleTray(chassis);
        if (TryComp<BorgChassisComponent>(chassis, out var chassisComp))
            UpdateUI(chassis, chassisComp);
    }

    /// <summary>Called by the module system after a module is selected.</summary>
    public void WgOnModuleSelected(EntityUid chassis, EntityUid module)
    {
        if (!WgIsSs13Mode(chassis) || _wgRecomputing || TerminatingOrDeleted(chassis))
            return;

        RefreshModuleTray(chassis);
        if (TryComp<BorgChassisComponent>(chassis, out var component))
            UpdateUI(chassis, component);
    }

    /// <summary>Called by the module system after the selected module is unselected.</summary>
    public void WgOnModuleUnselected(EntityUid chassis, EntityUid? module)
    {
        if (!WgIsSs13Mode(chassis) || _wgRecomputing || TerminatingOrDeleted(chassis))
            return;

        var oldFlag = _wgUpdatingTray;
        _wgUpdatingTray = true;
        try
        {
            if (module is { } source && !TerminatingOrDeleted(source))
                WgClearSlotsForModule(chassis, source);
        }
        finally
        {
            _wgUpdatingTray = oldFlag;
        }

        RefreshModuleTray(chassis);
        if (TryComp<BorgChassisComponent>(chassis, out var component))
            UpdateUI(chassis, component);
    }

    private void OnSelectTrayItemMessage(Entity<BorgChassisComponent> ent, ref BorgSelectTrayItemBuiMessage args)
    {
        if (!WgIsSs13Mode(ent.Owner))
            return;

        if (TryGetEntity(args.Module, out var module))
        {
            EntityUid? itemUid = null;
            if (TryGetEntity(args.Item, out var supplied))
                itemUid = supplied;
            TrySelectTrayItem(ent.Owner, module.Value, args.Index, args.Droppable, itemUid, args.Actor);
            return;
        }

        if (TryGetEntity(args.Item, out var item))
            TrySelectTrayItem(ent.Owner, item.Value, args.Actor);
    }

    private void OnClearTraySlotMessage(Entity<BorgChassisComponent> ent, ref BorgClearTraySlotBuiMessage args)
    {
        if (!WgIsSs13Mode(ent.Owner))
            return;

        TryClearTraySlot(ent.Owner, args.Slot);
    }

    private void WgOnGetUsedEntity(Entity<BorgChassisComponent> ent, ref GetUsedEntityEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner) || args.Used is not { } used)
            return;

        if (!WgIsProvidedItemAvailable(ent.Owner, used))
            args.Used = null;
    }

    private void WgOnUseAttempt(Entity<BorgChassisComponent> ent, ref UseAttemptEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner))
            return;

        if (!WgIsProvidedItemAvailable(ent.Owner, args.Used))
            args.Cancel();
    }

    private void WgOnInteractionAttempt(Entity<BorgChassisComponent> ent, ref InteractionAttemptEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner))
            return;

        if (!TryComp<HandsComponent>(ent.Owner, out var hands) || hands.ActiveHandEntity is not { } held)
            return;

        if (!WgIsProvidedItemAvailable(ent.Owner, held))
            args.Cancelled = true;
    }

    private void WgOnDidEquipHand(Entity<BorgChassisComponent> ent, ref DidEquipHandEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner) || _wgUpdatingTray || TerminatingOrDeleted(ent.Owner))
            return;

        if (!args.Hand.Name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
            return;

        // The placeholder swap raises its own completion event; refreshing mid-swap sees half-moved items.
        if (HasComp<HandPlaceholderComponent>(args.Equipped))
            return;

        RefreshModuleTray(ent.Owner);
        UpdateUI(ent.Owner, ent.Comp);
    }

    private void WgOnDidUnequipHand(Entity<BorgChassisComponent> ent, ref DidUnequipHandEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner) || _wgUpdatingTray || TerminatingOrDeleted(ent.Owner))
            return;

        if (!args.Hand.Name.StartsWith(WgSlotHandPrefix, StringComparison.Ordinal))
            return;

        // A droppable item is about to swap in its placeholder; wait for the swap completion event.
        if (TryComp<HandPlaceholderRemoveableComponent>(args.Unequipped, out var removeable) && removeable.Enabled)
            return;

        // Picking an item up with an empty gripper hand moves the placeholder first; wait for the picked item.
        if (HasComp<HandPlaceholderComponent>(args.Unequipped))
            return;

        RefreshModuleTray(ent.Owner);
        UpdateUI(ent.Owner, ent.Comp);
    }

    private void WgOnActiveHandChanged(Entity<BorgChassisComponent> ent, ref ActiveHandChangedEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner) || _wgUpdatingTray || TerminatingOrDeleted(ent.Owner))
            return;

        if (!TryComp<HandsComponent>(ent.Owner, out var hands))
            return;

        var tray = WgEnsureTray(ent.Owner);
        WgSyncActiveSlot(ent.Owner, tray, hands);
        UpdateUI(ent.Owner, ent.Comp);
    }

    private void WgOnHandPlaceholderSwapped(Entity<BorgChassisComponent> ent, ref WgHandPlaceholderSwappedEvent args)
    {
        if (!WgIsSs13Mode(ent.Owner) || _wgUpdatingTray || TerminatingOrDeleted(ent.Owner))
            return;

        RefreshModuleTray(ent.Owner);
        UpdateUI(ent.Owner, ent.Comp);
    }

    private void WgOnStackCountChanged(Entity<StackComponent> ent, ref StackCountChangedEvent args)
    {
        if (args.OldCount == args.NewCount)
            return;

        var parent = Transform(ent).ParentUid;
        EntityUid? chassis = null;
        if (HasComp<BorgChassisComponent>(parent))
            chassis = parent;
        else if (parent.IsValid() && HasComp<BorgChassisComponent>(Transform(parent).ParentUid))
            chassis = Transform(parent).ParentUid;

        if (chassis is not { } borg ||
            !TryComp<BorgChassisComponent>(borg, out var component) ||
            !WgIsSs13Mode(borg))
            return;

        UpdateUI(borg, component);
    }

    /// <summary>Adds the tray and upgrades to the cyborg's interface state.</summary>
    public void WgPopulateBorgUi(EntityUid uid, BorgChassisComponent component, BorgBuiState state)
    {
        state.WgSs13Mode = WgIsSs13Mode(uid);
        state.Upgrades.Clear();
        if (!state.WgSs13Mode)
        {
            state.Tray.Clear();
            return;
        }

        RefreshModuleTray(uid);
        var tray = WgEnsureTray(uid);

        state.TraySlotCount = tray.MaxSlots;
        state.TrayActiveSlot = tray.ActiveSlot;
        state.TraySlots.Clear();
        state.TraySlotPrototypes.Clear();
        state.TraySlotNames.Clear();
        state.TraySlotAvailable.Clear();
        state.TraySlotStackCounts.Clear();
        state.TraySlotRefillable.Clear();
        for (var i = 0; i < tray.Slots.Count; i++)
        {
            var slot = tray.Slots[i];
            var valid = slot is { Valid: true } && Exists(slot.Value) && !TerminatingOrDeleted(slot.Value);
            var placeholder = valid && HasComp<HandPlaceholderComponent>(slot!.Value);
            state.TraySlots.Add(valid ? GetNetEntity(slot!.Value) : default);
            state.TraySlotAvailable.Add(valid && !placeholder);

            var slotStackCount = 0;
            var slotRefillable = false;
            if (valid && TryComp<StackComponent>(slot!.Value, out var stack))
            {
                slotStackCount = stack.Count;
                slotRefillable = HasComp<WGBorgStackRefillComponent>(slot.Value);
            }

            state.TraySlotStackCounts.Add(slotStackCount);
            state.TraySlotRefillable.Add(slotRefillable);

            string prototype = string.Empty;
            string slotName = string.Empty;
            if (valid)
            {
                slotName = Name(slot!.Value);
                prototype = WgProtoId(slot.Value);
                if (placeholder)
                {
                    var bound = tray.Entries.FirstOrDefault(e =>
                        e.Module == tray.SlotModules[i] &&
                        e.Index == tray.SlotIndexes[i] &&
                        e.Droppable == tray.SlotDroppable[i]);
                    if (bound != null)
                    {
                        prototype = bound.Prototype;
                        slotName = bound.Name;
                    }
                }
            }

            state.TraySlotPrototypes.Add(prototype);
            state.TraySlotNames.Add(slotName);
        }

        foreach (var entry in tray.Entries)
        {
            var available = WgTrayEntryAvailable(uid, entry);
            var itemNet = available && entry.Item is { } item && Exists(item) ? GetNetEntity(item) : default;
            var stackCount = 0;
            var refillable = false;
            if (available && entry.Item is { } stackItem &&
                Exists(stackItem) &&
                TryComp<StackComponent>(stackItem, out var entryStack))
            {
                stackCount = entryStack.Count;
                refillable = HasComp<WGBorgStackRefillComponent>(stackItem);
            }

            var active = false;
            if (entry.Item is { })
            {
                for (var i = 0; i < tray.Slots.Count; i++)
                {
                    if (tray.SlotModules[i] == entry.Module &&
                        tray.SlotIndexes[i] == entry.Index &&
                        tray.SlotDroppable[i] == entry.Droppable)
                    {
                        active = true;
                        break;
                    }
                }
            }

            state.Tray.Add(new BorgTrayItemState(
                GetNetEntity(entry.Module),
                itemNet,
                entry.Index,
                entry.Droppable,
                active,
                available,
                stackCount,
                refillable,
                entry.Name,
                entry.Prototype));
        }

        foreach (var upgrade in WgGetInstalledUpgrades(uid))
        {
            if (!TryComp<BorgUpgradeComponent>(upgrade, out var upgradeComp))
                continue;

            state.Upgrades.Add(new BorgUpgradeState(GetNetEntity(upgrade), Name(upgrade), upgradeComp.Removable));
        }
    }
}
