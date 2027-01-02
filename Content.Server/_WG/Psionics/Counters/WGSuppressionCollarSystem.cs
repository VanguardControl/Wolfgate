using Content.Server.Popups;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Audio;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Counters;

/// <summary>
/// The suppression collar and its controller. What a setting does to an Esper is the lab's own rule, in
/// <see cref="Lab.WGEsperInterferenceSystem"/>, which asks <see cref="Strongest"/> what somebody wears.
/// </summary>
public sealed partial class WGSuppressionCollarSystem : SharedWGSuppressionCollarSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly VerbCategory SettingCategory =
        new("wg-collar-verb-setting", "/Textures/Interface/VerbIcons/settings.svg.192dpi.png");

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSuppressionCollarComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSuppressionCollarComponent, ComponentShutdown>(OnCollarShutdown);
        SubscribeLocalEvent<WGSuppressionCollarComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGSuppressionCollarComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGSuppressionCollarComponent, ExaminedEvent>(OnCollarExamined);
        SubscribeLocalEvent<WGSuppressionCollarComponent, GetVerbsEvent<EquipmentVerb>>(OnVerbs);
        SubscribeLocalEvent<WGSuppressionCollarComponent, InventoryRelayedEvent<GetVerbsEvent<EquipmentVerb>>>(OnWornVerbs);
        SubscribeLocalEvent<WGSuppressionCollarComponent, WGCollarStruggleDoAfterEvent>(OnStruggled);
        SubscribeLocalEvent<WGSuppressionCollarComponent, WGCollarSetDoAfterEvent>(OnSet);

        SubscribeLocalEvent<WGCollarControllerComponent, ComponentShutdown>(OnControllerShutdown);
        SubscribeLocalEvent<WGCollarControllerComponent, AfterInteractEvent>(OnTap);
        SubscribeLocalEvent<WGCollarControllerComponent, ExaminedEvent>(OnControllerExamined);
        SubscribeLocalEvent<WGCollarControllerComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGCollarControllerComponent, WGCollarSetLevelMessage>(OnLevelMessage);
        SubscribeLocalEvent<WGCollarControllerComponent, WGCollarSetLockMessage>(OnLockMessage);
        SubscribeLocalEvent<WGCollarControllerComponent, WGCollarUnlinkMessage>(OnUnlinkMessage);
    }

    /// <summary>The strongest setting among the collars somebody has on, and the collar it comes from.</summary>
    public WGEsperInterferenceLevel Strongest(EntityUid wearer, out EntityUid? source)
    {
        var level = WGEsperInterferenceLevel.Off;
        source = null;
        var slots = _inventory.GetSlotEnumerator(wearer, SlotFlags.NECK);
        while (slots.NextItem(out var item))
        {
            if (!TryComp<WGSuppressionCollarComponent>(item, out var collar) || collar.Level <= level)
                continue;

            level = collar.Level;
            source = item;
        }

        return level;
    }

    /// <summary>Whoever has this collar round their neck. One in a bag or a hand is worn by nobody.</summary>
    public EntityUid? Wearer(EntityUid collar)
    {
        return _inventory.InSlotWithFlags(collar, SlotFlags.NECK) ? Transform(collar).ParentUid : null;
    }

    public void SetLevel(Entity<WGSuppressionCollarComponent> ent, WGEsperInterferenceLevel level)
    {
        if (ent.Comp.Level == level || !Enum.IsDefined(level))
            return;

        ent.Comp.Level = level;
        Changed(ent);
        if (Wearer(ent) is { } wearer)
            _popup.PopupEntity(Loc.GetString("wg-collar-click"), wearer, wearer);
    }

    public void SetLocked(Entity<WGSuppressionCollarComponent> ent, bool locked)
    {
        if (ent.Comp.Locked == locked)
            return;

        ent.Comp.Locked = locked;
        Changed(ent);
        if (Wearer(ent) is { } wearer)
            _popup.PopupEntity(Loc.GetString(locked ? "wg-collar-locks" : "wg-collar-unlocks"), wearer, wearer);
    }

    private void Changed(Entity<WGSuppressionCollarComponent> ent)
    {
        Dirty(ent);
        Show(ent);
        _audio.PlayPvs(ent.Comp.Click, ent);
        if (ent.Comp.Controller is { } controller && TryComp<WGCollarControllerComponent>(controller, out var comp))
            Report((controller, comp));
    }

    private void Show(Entity<WGSuppressionCollarComponent> ent)
    {
        _appearance.SetData(ent, WGCollarVisuals.Level, ent.Comp.Level);
        _ambient.SetAmbience(ent, ent.Comp.Level != WGEsperInterferenceLevel.Off && Wearer(ent) != null);
    }

    private void OnMapInit(Entity<WGSuppressionCollarComponent> ent, ref MapInitEvent args)
    {
        Show(ent);
    }

    private void OnEquipped(Entity<WGSuppressionCollarComponent> ent, ref GotEquippedEvent args)
    {
        if ((args.SlotFlags & SlotFlags.NECK) == 0)
            return;

        Show(ent);
        if (ent.Comp.Locked)
            _popup.PopupEntity(Loc.GetString("wg-collar-locked-on"), args.Equipee, args.Equipee, PopupType.MediumCaution);
    }

    private void OnUnequipped(Entity<WGSuppressionCollarComponent> ent, ref GotUnequippedEvent args)
    {
        _ambient.SetAmbience(ent, false);
    }

    private void OnCollarExamined(Entity<WGSuppressionCollarComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(WGSuppressionCollarComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-collar-examine-setting", ("level", LevelName(ent.Comp.Level))));
            args.PushMarkup(Loc.GetString(ent.Comp.Locked ? "wg-collar-examine-locked" : "wg-collar-examine-unlocked"));
        }
    }

    private string LevelName(WGEsperInterferenceLevel level)
    {
        return Loc.GetString($"wg-esper-interference-name-{WGEsperInterference.Key(level)}");
    }

    // By hand

    private void OnWornVerbs(Entity<WGSuppressionCollarComponent> ent, ref InventoryRelayedEvent<GetVerbsEvent<EquipmentVerb>> args)
    {
        OnVerbs(ent, ref args.Args);
    }

    private void OnVerbs(Entity<WGSuppressionCollarComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        if (Wearer(ent) == user)
        {
            if (ent.Comp.Locked)
            {
                args.Verbs.Add(new EquipmentVerb
                {
                    Text = Loc.GetString("wg-collar-verb-struggle"),
                    Message = Loc.GetString("wg-collar-verb-struggle-tip", ("seconds", (int) ent.Comp.StruggleTime.TotalSeconds)),
                    Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/unlock.svg.192dpi.png")),
                    Act = () => Struggle(ent, user),
                });
            }

            return;
        }

        foreach (var level in Enum.GetValues<WGEsperInterferenceLevel>())
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Category = SettingCategory,
                Priority = -(int) level,
                Text = LevelName(level),
                Message = Loc.GetString($"wg-collar-tip-{WGEsperInterference.Key(level)}"),
                Disabled = level == ent.Comp.Level,
                Act = () => ByHand(ent, user, level, ent.Comp.Locked),
            });
        }

        var locked = ent.Comp.Locked;
        args.Verbs.Add(new EquipmentVerb
        {
            Text = Loc.GetString(locked ? "wg-collar-verb-unlock" : "wg-collar-verb-lock"),
            Icon = new SpriteSpecifier.Texture(new(locked
                ? "/Textures/Interface/VerbIcons/unlock.svg.192dpi.png"
                : "/Textures/Interface/VerbIcons/lock.svg.192dpi.png")),
            Act = () => ByHand(ent, user, null, !locked),
        });
    }

    /// <summary>Changes the setting, or the lock if no setting is given. On somebody's neck it takes a moment beside them.</summary>
    private void ByHand(Entity<WGSuppressionCollarComponent> ent, EntityUid user, WGEsperInterferenceLevel? level, bool locked)
    {
        var ev = new WGCollarSetDoAfterEvent(level, locked);
        if (Wearer(ent) is not { } wearer)
        {
            Apply(ent, ev);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.SetTime, ev, ent, wearer, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2f,
        });
    }

    private void OnSet(Entity<WGSuppressionCollarComponent> ent, ref WGCollarSetDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Apply(ent, args);
    }

    private void Apply(Entity<WGSuppressionCollarComponent> ent, WGCollarSetDoAfterEvent change)
    {
        if (change.Level is { } level)
            SetLevel(ent, level);
        else
            SetLocked(ent, change.Locked);
    }

    /// <summary>The wearer starts working a locked collar loose, so that nobody is left in one for a whole round.</summary>
    public bool Struggle(Entity<WGSuppressionCollarComponent> ent, EntityUid wearer)
    {
        if (Wearer(ent) != wearer || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, wearer, ent.Comp.StruggleTime,
                new WGCollarStruggleDoAfterEvent(), ent, wearer, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                BreakOnHandChange = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-collar-struggle-self"), wearer, wearer);
        _popup.PopupEntity(Loc.GetString("wg-collar-struggle-others", ("wearer", Identity.Entity(wearer, EntityManager))),
            wearer, Robust.Shared.Player.Filter.PvsExcept(wearer), true, PopupType.MediumCaution);
        return true;
    }

    private void OnStruggled(Entity<WGSuppressionCollarComponent> ent, ref WGCollarStruggleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || Wearer(ent) != args.User)
            return;

        args.Handled = true;
        SetLocked(ent, false);
        if (_inventory.TryGetContainingSlot(ent.Owner, out var slot))
            _inventory.TryUnequip(args.User, slot.Name);
    }

    // The controller

    private void OnTap(Entity<WGCollarControllerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!TryComp<WGSuppressionCollarComponent>(target, out var collar))
        {
            if (Worn(target) is not { } worn)
                return;
            (target, collar) = worn;
        }

        args.Handled = true;
        Link(ent, (target, collar), args.User);
    }

    private Entity<WGSuppressionCollarComponent>? Worn(EntityUid wearer)
    {
        var slots = _inventory.GetSlotEnumerator(wearer, SlotFlags.NECK);
        while (slots.NextItem(out var item))
        {
            if (TryComp<WGSuppressionCollarComponent>(item, out var collar))
                return (item, collar);
        }

        return null;
    }

    /// <summary>
    /// Links a collar, taking it from any other controller. One locked round a neck keeps the controller it has, and its
    /// wearer can't link it at all, or a second controller would open every collar there is.
    /// </summary>
    public bool Link(Entity<WGCollarControllerComponent> ent, Entity<WGSuppressionCollarComponent> collar, EntityUid user)
    {
        string? refusal = null;
        var worn = collar.Comp.Locked && Wearer(collar) != null;
        if (collar.Comp.Controller == ent.Owner)
            refusal = "wg-collar-link-already";
        else if (worn && (Wearer(collar) == user || Exists(collar.Comp.Controller)))
            refusal = "wg-collar-link-locked";
        else if (ent.Comp.Collars.Count >= ent.Comp.Max)
            refusal = "wg-collar-link-full";

        if (refusal != null)
        {
            _popup.PopupEntity(Loc.GetString(refusal), user, user);
            return false;
        }

        Unlink(collar);
        collar.Comp.Controller = ent;
        ent.Comp.Collars.Add(collar);
        _audio.PlayPvs(collar.Comp.Click, ent);
        _popup.PopupEntity(Loc.GetString("wg-collar-linked", ("n", ent.Comp.Collars.Count), ("max", ent.Comp.Max)), user, user);
        Report(ent);
        return true;
    }

    private void Unlink(Entity<WGSuppressionCollarComponent> collar)
    {
        if (collar.Comp.Controller is not { } old)
            return;

        collar.Comp.Controller = null;
        if (!TryComp<WGCollarControllerComponent>(old, out var controller))
            return;

        controller.Collars.Remove(collar);
        Report((old, controller));
    }

    private void OnCollarShutdown(Entity<WGSuppressionCollarComponent> ent, ref ComponentShutdown args)
    {
        Unlink(ent);
    }

    private void OnControllerShutdown(Entity<WGCollarControllerComponent> ent, ref ComponentShutdown args)
    {
        foreach (var uid in ent.Comp.Collars)
        {
            if (TryComp<WGSuppressionCollarComponent>(uid, out var collar))
                collar.Controller = null;
        }

        ent.Comp.Collars.Clear();
    }

    private void OnControllerExamined(Entity<WGCollarControllerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-collar-controller-examine", ("n", ent.Comp.Collars.Count), ("max", ent.Comp.Max)));
    }

    private bool Reaches(Entity<WGCollarControllerComponent> ent, EntityUid collar)
    {
        return _transform.GetMapCoordinates(ent).InRange(_transform.GetMapCoordinates(collar), ent.Comp.Range);
    }

    /// <summary>The linked collar a message names, if the controller still reaches it.</summary>
    private Entity<WGSuppressionCollarComponent>? Linked(Entity<WGCollarControllerComponent> ent, NetEntity named)
    {
        return TryGetEntity(named, out var uid) && ent.Comp.Collars.Contains(uid.Value) && Reaches(ent, uid.Value)
               && TryComp<WGSuppressionCollarComponent>(uid, out var collar)
            ? (uid.Value, collar)
            : null;
    }

    private void OnLevelMessage(Entity<WGCollarControllerComponent> ent, ref WGCollarSetLevelMessage args)
    {
        if (Linked(ent, args.Collar) is { } collar)
            SetLevel(collar, args.Level);
    }

    private void OnLockMessage(Entity<WGCollarControllerComponent> ent, ref WGCollarSetLockMessage args)
    {
        if (Linked(ent, args.Collar) is { } collar)
            SetLocked(collar, args.Locked);
    }

    private void OnUnlinkMessage(Entity<WGCollarControllerComponent> ent, ref WGCollarUnlinkMessage args)
    {
        // One out of reach can be let go too, or a lost collar would fill the controller for good.
        if (TryGetEntity(args.Collar, out var uid) && ent.Comp.Collars.Contains(uid.Value)
            && TryComp<WGSuppressionCollarComponent>(uid, out var collar))
            Unlink((uid.Value, collar));
    }

    private void OnOpened(Entity<WGCollarControllerComponent> ent, ref BoundUIOpenedEvent args)
    {
        Report(ent);
    }

    private void Report(Entity<WGCollarControllerComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, WGCollarControllerUiKey.Key))
            return;

        var entries = new List<WGCollarEntry>();
        foreach (var uid in ent.Comp.Collars)
        {
            if (!TryComp<WGSuppressionCollarComponent>(uid, out var collar))
                continue;

            var reach = Reaches(ent, uid);
            var wearer = reach && Wearer(uid) is { } who ? Identity.Name(who, EntityManager) : null;
            entries.Add(new WGCollarEntry(GetNetEntity(uid), wearer, reach, collar.Level, collar.Locked));
        }

        _ui.SetUiState(ent.Owner, WGCollarControllerUiKey.Key, new WGCollarControllerState(entries.ToArray(), ent.Comp.Max));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(1);
        var controllers = EntityQueryEnumerator<WGCollarControllerComponent>();
        while (controllers.MoveNext(out var uid, out var comp))
        {
            Report((uid, comp));
        }
    }
}
