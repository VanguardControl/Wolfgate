using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Grows a Protean's harness and weave, powers the harness from its nanomass and makes its plates cost mass. Growing
/// waits a tick, so a job's gear is already on and the bag it came with can be emptied into the harness.
/// </summary>
public sealed partial class WGProteanHarnessSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSystem _protean = default!;

    public const string BackSlot = "back";
    public const string WeaveSlot = "jumpsuit";

    private static readonly TimeSpan ScaleInterval = TimeSpan.FromSeconds(1);

    /// <summary>Proteans that may be missing a harness or weave.</summary>
    private readonly HashSet<EntityUid> _growing = new();

    private TimeSpan _nextScale;

    public override void Initialize()
    {
        base.Initialize();
        InitializeSearch();

        SubscribeLocalEvent<WGProteanPatternsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanPatternsComponent, DidUnequipEvent>(OnDidUnequip);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanSlackEvent>(OnSlack);
        SubscribeLocalEvent<WGProteanPatternsComponent, WGProteanCollapsingEvent>(OnCollapsing);
        SubscribeLocalEvent<WGProteanHarnessComponent, ModSuitGetBatteryEvent>(OnGetBattery);
        SubscribeLocalEvent<WGProteanHarnessComponent, GotUnequippedEvent>(OnHarnessUnequipped);
        SubscribeLocalEvent<WGProteanHarnessComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnDamageModify);
        SubscribeLocalEvent<WGProteanHarnessComponent, WGEnergyShieldBlockAttemptEvent>(OnShieldBlock);
        SubscribeLocalEvent<WGProteanHarnessComponent, WGEnergyShieldStoppedEvent>(OnShieldStopped);
        SubscribeLocalEvent<WGProteanHarnessComponent, InventoryRelayedEvent<FindInventoryBatteryEvent>>(OnFindBattery);
        SubscribeLocalEvent<WGProteanWeaveComponent, InteractUsingEvent>(OnWeaveInteractUsing);
        SubscribeLocalEvent<WGProteanWeaveComponent, GotUnequippedEvent>(OnWeaveUnequipped);
    }

    private void OnMapInit(Entity<WGProteanPatternsComponent> ent, ref MapInitEvent args)
    {
        _growing.Add(ent);
    }

    private void OnDidUnequip(Entity<WGProteanPatternsComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Slot is BackSlot or WeaveSlot)
            _growing.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_growing.Count > 0)
        {
            var growing = _growing.ToArray();
            _growing.Clear();
            foreach (var uid in growing)
            {
                if (!TerminatingOrDeleted(uid) && TryComp(uid, out WGProteanPatternsComponent? patterns))
                    Grow((uid, patterns));
            }
        }

        if (_timing.CurTime < _nextScale)
            return;

        _nextScale = _timing.CurTime + ScaleInterval;
        var query = EntityQueryEnumerator<WGProteanHarnessComponent, ModSuitComponent>();
        while (query.MoveNext(out var uid, out var harness, out var suit))
        {
            var draw = harness.Protean is { } protean ? _nanomass.ModuleDraw(protean) : 1f;
            draw *= ContactScale(harness);
            _modSuit.SetDrainScale((uid, suit), harness.MassPerJoule * draw);
        }
    }

    /// <summary>What a worn Protean's upkeep and its suit's draw come to, for the slots it covers with nothing of its host's under it.</summary>
    public float ContactScale(WGProteanHarnessComponent harness)
    {
        return MathF.Max(0f, 1f - harness.ContactSaving * harness.Contact);
    }

    /// <summary>A Protean's harness: on its own back, on its host's while it is worn, or the one a bonded Protean is stapled into.</summary>
    public Entity<WGProteanHarnessComponent, ModSuitComponent>? GetHarness(EntityUid protean)
    {
        if (TryComp(protean, out WGProteanBondedComponent? bonded))
        {
            if (TryComp(bonded.Harness, out WGProteanHarnessComponent? bondedHarness) && TryComp(bonded.Harness, out ModSuitComponent? bondedSuit))
                return (bonded.Harness.Value, bondedHarness, bondedSuit);
            return null;
        }

        if (TryComp(protean, out WGProteanWornComponent? worn))
        {
            if (TryComp(worn.Harness, out WGProteanHarnessComponent? carried) && TryComp(worn.Harness, out ModSuitComponent? carriedSuit))
                return (worn.Harness, carried, carriedSuit);
            return null;
        }

        if (_inventory.TryGetSlotEntity(protean, BackSlot, out var back)
            && TryComp(back, out WGProteanHarnessComponent? harness)
            && TryComp(back, out ModSuitComponent? suit))
            return (back.Value, harness, suit);

        return null;
    }

    private void Grow(Entity<WGProteanPatternsComponent> ent)
    {
        // A worn Protean's harness is on its host; a bonded one lives in its harness and grows nothing.
        if (HasComp<WGProteanWornComponent>(ent) || HasComp<WGProteanBondedComponent>(ent))
            return;

        // Only the harness a Protean spawns with brings the metal, and only if it grew that one itself.
        var first = !ent.Comp.Stocked;
        ent.Comp.Stocked = true;
        if (GetHarness(ent) == null)
        {
            GrowHarness(ent);
            if (first && ent.Comp.Stock is { } stock && GetHarness(ent) is { } grown)
                Stow(ent, grown.Owner, SpawnAttachedTo(stock, Transform(ent).Coordinates));
        }

        if (!_inventory.TryGetSlotEntity(ent, WeaveSlot, out _) && _inventory.HasSlot(ent, WeaveSlot))
            GrowInto(ent, ent.Comp.Weave, WeaveSlot);

        ShedHardsuits(ent);
    }

    /// <summary>
    /// Takes off any hardsuit a forced equip (a job loadout) got past the refusal, into the harness or at the
    /// Protean's feet.
    /// </summary>
    private void ShedHardsuits(EntityUid uid)
    {
        if (!TryComp(uid, out WGProteanComponent? protean)
            || !_inventory.TryGetContainerSlotEnumerator(uid, out var enumerator))
            return;

        var slots = new List<string>();
        while (enumerator.NextItem(out var item, out var slot))
        {
            // Plates are the Protean's own.
            if (!HasComp<ModPartComponent>(item) && _protean.IsHardsuitPiece((uid, protean), item))
                slots.Add(slot.Name);
        }

        if (slots.Count == 0)
            return;

        var harness = GetHarness(uid);
        foreach (var slot in slots)
        {
            if (!_inventory.TryUnequip(uid, slot, out var removed, silent: true, force: true))
                continue;

            // A helmet goes back into its suit.
            if (HasComp<AttachedClothingComponent>(removed) && _container.IsEntityInContainer(removed.Value))
                continue;

            if (harness is { } held)
                Stow(uid, held, removed.Value);
        }

        _popup.PopupEntity(Loc.GetString(protean.HardsuitRefuse), uid, uid);
    }

    /// <summary>Grows a Protean's weave on someone else, a host with nothing in their jumpsuit slot.</summary>
    public EntityUid? GrowWeave(EntityUid protean, EntityUid wearer)
    {
        return TryComp(protean, out WGProteanPatternsComponent? patterns) ? GrowInto(wearer, patterns.Weave, WeaveSlot) : null;
    }

    private EntityUid? GrowInto(EntityUid protean, string prototype, string slot)
    {
        var grown = SpawnAttachedTo(prototype, Transform(protean).Coordinates);
        if (_inventory.TryEquip(protean, grown, slot, silent: true, force: true))
            return grown;

        Del(grown);
        return null;
    }

    /// <summary>Puts the harness on, emptying whatever bag was in its place into it.</summary>
    private void GrowHarness(Entity<WGProteanPatternsComponent> ent)
    {
        if (!_inventory.HasSlot(ent, BackSlot))
            return;

        EntityUid? worn = null;
        if (_inventory.TryGetSlotEntity(ent, BackSlot, out _)
            && !_inventory.TryUnequip(ent, BackSlot, out worn, silent: true, force: true))
            return;

        if (GrowInto(ent, ent.Comp.Harness, BackSlot) is not { } harness)
            return;

        var comp = EnsureComp<WGProteanHarnessComponent>(harness);
        comp.Protean = ent;
        Dirty(harness, comp);

        if (worn is { } old)
        {
            if (TryComp(old, out StorageComponent? bag) && !HasComp<ModSuitComponent>(old))
            {
                foreach (var item in bag.Container.ContainedEntities.ToArray())
                {
                    Stow(ent, harness, item);
                }

                QueueDel(old);
            }
            else
            {
                Stow(ent, harness, old);
            }
        }

        var ev = new WGProteanHarnessGrownEvent(harness);
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>Puts an item into the harness's storage, or at the Protean's feet if it doesn't fit.</summary>
    public void Stow(EntityUid protean, EntityUid harness, EntityUid item)
    {
        if (!_storage.Insert(harness, item, out _, playSound: false))
            _transform.DropNextTo(item, protean);
    }

    /// <summary>
    /// Nothing takes a harness off a Protean but code that forces it, such as a polymorph or an admin changing its
    /// outfit. The Protean keeps its removable modules and what was inside, and grows another. Taking it off a host
    /// is the worn system's, which makes the Protean let go.
    /// </summary>
    private void OnHarnessUnequipped(Entity<WGProteanHarnessComponent> ent, ref GotUnequippedEvent args)
    {
        if (ent.Comp.Moving || ent.Comp.Protean != args.Equipee || TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.Equipee))
            return;

        var coords = _transform.GetMoverCoordinates(args.Equipee);
        var modules = 0;
        if (TryComp(ent, out ModSuitComponent? comp))
        {
            Entity<ModSuitComponent> suit = (ent.Owner, comp);
            if (comp.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate(suit, true);
            _modSuit.RetractAll(suit);

            foreach (var module in comp.ModulesContainer.ContainedEntities.ToArray())
            {
                if (!_modSuit.TryRemoveModule(suit, module, null))
                    continue;

                _transform.SetCoordinates(module, coords);
                modules++;
            }
        }

        var items = SpillStorage(ent, coords);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"{ToPrettyString(args.Equipee):player} had their harness {ToPrettyString(ent.Owner):harness} forced off; {modules} modules and {items} items fell out");
        QueueDel(ent);
    }

    /// <summary>Drops everything in a harness's storage on the spot, and says how many items that was.</summary>
    private int SpillStorage(EntityUid harness, EntityCoordinates coords)
    {
        return TryComp(harness, out StorageComponent? storage)
            ? _container.EmptyContainer(storage.Container, true, coords).Count
            : 0;
    }

    /// <summary>The harness folds into the seed with its modules; what it carried lands beside it.</summary>
    private void OnCollapsing(Entity<WGProteanPatternsComponent> ent, ref WGProteanCollapsingEvent args)
    {
        if (GetHarness(ent) is not { } harness)
            return;

        var items = SpillStorage(harness, _transform.GetMoverCoordinates(ent.Owner));
        if (items > 0)
            _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} collapsed and {items} items fell out of their harness");
    }

    /// <summary>The weave only leaves the slot by force or for a real jumpsuit; either way it goes, and regrows when the slot is empty.</summary>
    private void OnWeaveUnequipped(Entity<WGProteanWeaveComponent> ent, ref GotUnequippedEvent args)
    {
        if (!TerminatingOrDeleted(ent) && !TerminatingOrDeleted(args.Equipee))
            QueueDel(ent);
    }

    private void OnGetBattery(Entity<WGProteanHarnessComponent> ent, ref ModSuitGetBatteryEvent args)
    {
        args.Handled = true;
        // A collapsed bonded Protean's seed is saving up to rebuild; the suit gets none of it.
        if (ent.Comp.Protean is { } protean
            && !(HasComp<WGProteanBondedComponent>(protean) && HasComp<WGProteanDormantComponent>(protean)))
            args.Battery = _nanomass.GetSeed(protean);
    }

    /// <summary>A charger would turn electricity into mass, so it finds no battery and is told why.</summary>
    private void OnFindBattery(Entity<WGProteanHarnessComponent> ent, ref InventoryRelayedEvent<FindInventoryBatteryEvent> args)
    {
        if (ent.Comp.Protean is not { } protean || _timing.CurTime < ent.Comp.NextChargerPopup)
            return;

        ent.Comp.NextChargerPopup = _timing.CurTime + ent.Comp.ChargerPopupInterval;
        _popup.PopupEntity(Loc.GetString("wg-protean-recharger-refuse"), protean, protean);
    }

    /// <summary>Plates are the Protean's own body: what they stop comes off its mass.</summary>
    private void OnDamageModify(Entity<WGProteanHarnessComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        if (ent.Comp.Protean is not { } protean || !TryComp(ent, out ModSuitComponent? suit))
            return;

        var before = Harm(args.Args.OriginalDamage);
        if (before <= 0f)
            return;

        var damage = args.Args.OriginalDamage;
        foreach (var part in _modSuit.GetDeployedParts((ent, suit)))
        {
            if (TryComp(part, out ArmorComponent? armor))
                damage = DamageSpecifier.ApplyModifierSet(damage, DamageSpecifier.PenetrateArmor(armor.Modifiers, args.Args.ArmorPenetration));
        }

        var stopped = before - Harm(damage);
        if (stopped > 0f)
            _nanomass.SpendMass(protean, stopped * ent.Comp.SoakCost);
    }

    /// <summary>A shield grown from the harness has nothing behind it while its Protean is thin.</summary>
    private void OnShieldBlock(Entity<WGProteanHarnessComponent> ent, ref WGEnergyShieldBlockAttemptEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGNanomassComponent? nanomass) && nanomass.Thin)
            args.Blocked = false;
    }

    /// <summary>What a shield grown from the harness stops costs as much as what the plates do.</summary>
    private void OnShieldStopped(Entity<WGProteanHarnessComponent> ent, ref WGEnergyShieldStoppedEvent args)
    {
        if (ent.Comp.Protean is { } protean)
            _nanomass.SpendMass(protean, args.Amount * ent.Comp.SoakCost);
    }

    private static float Harm(DamageSpecifier damage)
    {
        return damage.DamageDict.Values.Where(v => v > FixedPoint2.Zero).Sum(v => v.Float());
    }

    private void OnSlack(Entity<WGProteanPatternsComponent> ent, ref WGProteanSlackEvent args)
    {
        if (GetHarness(ent) is not { } harness)
            return;

        Entity<ModSuitComponent> suit = (harness.Owner, harness.Comp2);
        if (harness.Comp1.Host is { } host && TryComp(ent, out WGProteanWornComponent? worn))
        {
            SlackWorn((ent.Owner, worn), suit, host, args.DropPlates);
            return;
        }

        if (suit.Comp.State != ModSuitState.Inactive)
            _modSuit.ForceDeactivate(suit, false);

        if (args.DropPlates && _modSuit.RetractAll(suit))
            _seats.Tell(ent, Loc.GetString("wg-protean-plates-drop"), PopupType.MediumCaution);
    }

    /// <summary>
    /// A worn Protean going slack takes its host's suit with it. The host gets one popup, as loud as the Protean's, or
    /// the suit's own broken seal line above it if they were sealed in.
    /// </summary>
    private void SlackWorn(Entity<WGProteanWornComponent> ent, Entity<ModSuitComponent> suit, EntityUid host, bool dropPlates)
    {
        var state = suit.Comp.State;
        var plated = _modSuit.GetDeployedParts(suit).Any();
        var line = !dropPlates ? "wg-protean-host-emp"
            : plated ? "wg-protean-host-thin-plates"
            : "wg-protean-host-thin";

        if (state == ModSuitState.Active)
            _modSuit.BreakSeal(suit, Loc.GetString(line));
        else if (state != ModSuitState.Inactive)
            _modSuit.ForceDeactivate(suit, true);

        if (state != ModSuitState.Active && (state != ModSuitState.Inactive || dropPlates && (plated || !ent.Comp.ToldThin)))
            _popup.PopupEntity(Loc.GetString(line), host, host, PopupType.MediumCaution);

        if (!dropPlates)
            return;

        ent.Comp.ToldThin = true;
        if (_modSuit.RetractAll(suit))
            _popup.PopupEntity(Loc.GetString("wg-protean-plates-drop"), ent, ent, PopupType.MediumCaution);
    }

    /// <summary>
    /// Clicking the weave with a jumpsuit puts the jumpsuit on in its place. The slot is swapped directly, because
    /// unequipping it would drop the pockets and ID that hang from it.
    /// </summary>
    private void OnWeaveInteractUsing(Entity<WGProteanWeaveComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled
            || !TryComp(args.Used, out ClothingComponent? clothing)
            || (clothing.Slots & SlotFlags.INNERCLOTHING) == 0
            || !_inventory.TryGetSlotContainer(args.User, WeaveSlot, out var container, out _)
            || container.ContainedEntity != ent.Owner
            || !_hands.TryDrop(args.User, args.Used, checkActionBlocker: false))
            return;

        // Leaving the slot deletes the weave; if the jumpsuit won't go on, it regrows.
        args.Handled = true;
        _container.Remove(ent.Owner, container, force: true);
        if (!_inventory.TryEquip(args.User, args.Used, WeaveSlot, silent: true, force: true))
            _hands.PickupOrDrop(args.User, args.Used);
    }
}
