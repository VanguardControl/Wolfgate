using System.Linq;
using Content.Server.EUI;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean worn by someone else: it rides inside its harness on the host's back and its plates deploy onto them.
/// Being worn is offered and accepted each time; binding on needs the host's yes again, and the host can always
/// tear free unless their consent toggle says otherwise.
/// </summary>
public sealed partial class WGProteanWornSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    private static readonly TimeSpan ContactInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextContact;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWearableComponent, GetVerbsEvent<InnateVerb>>(OnOfferVerb);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanLeaveActionEvent>(OnLeaveAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanBindActionEvent>(OnBindAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanSuitActionEvent>(OnSuitAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanAssistActionEvent>(OnAssistAction);
        SubscribeLocalEvent<WGProteanHostComponent, MobStateChangedEvent>(OnHostState);
        SubscribeLocalEvent<WGProteanHostComponent, PlayerDetachedEvent>(OnHostDetached);
        SubscribeLocalEvent<WGProteanHostComponent, EntityTerminatingEvent>(OnHostTerminating);
        SubscribeLocalEvent<WGProteanHarnessComponent, GetVerbsEvent<Verb>>(OnHarnessVerbs);
        SubscribeLocalEvent<WGProteanHarnessComponent, InteractUsingEvent>(OnHostFeeds);
        SubscribeLocalEvent<WGProteanHarnessComponent, ModSuitOperatorEvent>(OnOperator);
        SubscribeLocalEvent<WGProteanHostComponent, WGProteanTearDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGProteanAssistComponent, RefreshMovementSpeedModifiersEvent>(OnAssistSpeed);
        SubscribeLocalEvent<WGProteanAssistComponent, InteractionAttemptEvent>(OnAssistInteract);
        SubscribeLocalEvent<WGProteanAssistComponent, WGHealingDelayEvent>(OnAssistHealing);
        SubscribeLocalEvent<WGProteanAssistComponent, ModifyCarryDurationEvent>(OnAssistCarry);
        SubscribeLocalEvent<WGProteanAssistComponent, Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent>(OnAssistTools);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var assists = EntityQueryEnumerator<WGProteanAssistComponent>();
        var ended = new List<EntityUid>();
        while (assists.MoveNext(out var uid, out var assist))
        {
            if (now >= assist.Until)
                ended.Add(uid);
        }

        foreach (var uid in ended)
        {
            RemComp<WGProteanAssistComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
        }

        if (now < _nextContact)
            return;

        _nextContact = now + ContactInterval;
        var query = EntityQueryEnumerator<WGProteanHarnessComponent, ModSuitComponent>();
        while (query.MoveNext(out var uid, out var harness, out var suit))
        {
            if (harness.Protean is not { } protean || !TryComp(protean, out WGProteanWearableComponent? wearable))
                continue;

            var contact = Contact((uid, suit));
            _modSuit.SetBodyStepMultiplier((uid, suit), 1f - wearable.ContactSeal * contact);
            harness.Contact = contact;
            harness.ContactSaving = wearable.ContactSaving;
            Dirty(uid, harness);
        }
    }

    /// <summary>Slots the Protean covers with nothing of its wearer's under it: deployed plates that stashed nothing, and a weave.</summary>
    public int Contact(Entity<ModSuitComponent> suit)
    {
        var contact = 0;
        foreach (var part in _modSuit.GetDeployedParts(suit))
        {
            if (TryComp(part, out ModPartComponent? partComp) && partComp.StoredContainer.ContainedEntity == null)
                contact++;
        }

        if (suit.Comp.Wearer is { } wearer
            && _inventory.TryGetSlotEntity(wearer, WGProteanHarnessSystem.WeaveSlot, out var under)
            && HasComp<WGProteanWeaveComponent>(under))
            contact++;

        return contact;
    }

    private void OnOfferVerb(Entity<WGProteanWearableComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var host = args.Target;
        if (!args.CanInteract || !args.CanAccess || host == ent.Owner
            || HasComp<WGProteanComponent>(host)
            || !_players.TryGetSessionByEntity(host, out var session)
            || OfferRefusal(ent, host) != null)
            return;

        var protean = ent.Owner;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-offer-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/plus.svg.192dpi.png")),
            Act = () => Offer(protean, host, session),
        });
    }

    private LocId? OfferRefusal(EntityUid protean, EntityUid host)
    {
        if (HasComp<WGProteanWornComponent>(protean) || HasComp<WGProteanHostComponent>(host))
            return "wg-protean-shift-busy";

        if (_harness.GetHarness(protean) is not { } harness
            || harness.Comp2.State != ModSuitState.Inactive
            || _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any())
            return "wg-protean-shift-busy";

        return _inventory.HasSlot(host, WGProteanHarnessSystem.BackSlot)
               && !_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out _)
            ? null
            : "wg-protean-offer-no-room";
    }

    private void Offer(EntityUid protean, EntityUid host, ICommonSession session)
    {
        var name = Identity.Name(protean, EntityManager, host);
        _eui.OpenEui(new WGProteanAskEui(
            Loc.GetString("wg-protean-offer-title"),
            Loc.GetString("wg-protean-offer-body", ("name", name)),
            Loc.GetString("wg-protean-offer-accept"),
            Loc.GetString("wg-protean-offer-decline"),
            accepted =>
            {
                if (accepted && Exists(protean) && Exists(host) && _interaction.InRangeUnobstructed(protean, host))
                    TryWear(protean, host);
            }), session);
    }

    /// <summary>Puts the Protean on the host's back, inside its harness.</summary>
    public bool TryWear(EntityUid protean, EntityUid host)
    {
        if (OfferRefusal(protean, host) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), protean, protean);
            return false;
        }

        var harness = _harness.GetHarness(protean)!.Value;
        var worn = new WGProteanWornComponent { Host = host, Harness = harness };
        AddComp(protean, worn);

        harness.Comp1.Moving = true;
        _inventory.TryUnequip(protean, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        var equipped = _inventory.TryEquip(host, harness, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        harness.Comp1.Moving = false;
        if (!equipped)
        {
            RemComp<WGProteanWornComponent>(protean);
            _inventory.TryEquip(protean, harness, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
            return false;
        }

        harness.Comp1.Host = host;
        Dirty(harness.Owner, harness.Comp1);
        var rider = _container.EnsureContainer<ContainerSlot>(harness, WGProteanWornComponent.RiderContainer);
        _container.Insert(protean, rider, force: true);
        AddComp(host, new WGProteanHostComponent { Protean = protean });

        if (!_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.WeaveSlot, out _))
            worn.HostWeave = _harness.GrowWeave(protean, host);

        if (TryComp(protean, out WGProteanWearableComponent? wearable))
        {
            foreach (var proto in wearable.WornActions)
            {
                EntityUid? action = null;
                if (_actions.AddAction(protean, ref action, proto) && action is { } added)
                    worn.Actions.Add(added);
            }
        }

        Dirty(protean, worn);
        _popup.PopupEntity(Loc.GetString("wg-protean-worn-others", ("protean", Identity.Entity(protean, EntityManager)), ("host", Identity.Entity(host, EntityManager))), host);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} is now worn by {ToPrettyString(host):host}");
        return true;
    }

    /// <summary>Lets go of the host and stands up beside them, wearing its harness again.</summary>
    public void Leave(Entity<WGProteanWornComponent> ent, LocId? message = null)
    {
        var host = ent.Comp.Host;
        var harnessUid = ent.Comp.Harness;
        RemComp<WGProteanHostComponent>(host);

        if (TryComp(harnessUid, out WGProteanHarnessComponent? harness) && TryComp(harnessUid, out ModSuitComponent? suit))
        {
            if (suit.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate((harnessUid, suit), true);
            _modSuit.RetractAll((harnessUid, suit));

            harness.Moving = true;
            if (_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var back) && back == harnessUid)
                _inventory.TryUnequip(host, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
            harness.Host = null;
            harness.Bound = false;
            Dirty(harnessUid, harness);
        }

        // The host's place on the map, not in it: while the Protean rides, everything near it is inside something.
        var coords = _transform.ToCoordinates(_transform.GetMapCoordinates(host));
        if (_container.TryGetContainer(harnessUid, WGProteanWornComponent.RiderContainer, out var rider))
            _container.Remove(ent.Owner, rider, force: true, destination: coords);

        if (ent.Comp.HostWeave is { } weave && !TerminatingOrDeleted(weave))
        {
            _inventory.TryUnequip(host, WGProteanHarnessSystem.WeaveSlot, silent: true, force: true);
            QueueDel(weave);
        }

        foreach (var action in ent.Comp.Actions)
        {
            _actions.RemoveAction(ent.Owner, action);
        }

        RemComp<WGProteanWornComponent>(ent);
        if (harness != null)
        {
            _inventory.TryEquip(ent, harnessUid, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
            harness.Moving = false;
        }

        // Coming off a host leaves the body as soft as reforming does.
        if (_nanomass.GetSeed(ent) is { } seed && TryComp(seed, out WGProteanSeedComponent? seedComp))
            _status.TrySetStatusEffectDuration(ent, seedComp.FreshEffect, seedComp.FreshTime);

        if (message is { } line)
            _popup.PopupEntity(Loc.GetString(line), ent, ent, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("wg-protean-leave-others", ("protean", Identity.Entity(ent, EntityManager)), ("host", Identity.Entity(host, EntityManager))), ent, Filter.PvsExcept(ent), true);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} left {ToPrettyString(host):host}");
    }

    private void OnLeaveAction(Entity<WGProteanWornComponent> ent, ref WGProteanLeaveActionEvent args)
    {
        args.Handled = true;
        Leave(ent);
    }

    private void OnBindAction(Entity<WGProteanWornComponent> ent, ref WGProteanBindActionEvent args)
    {
        if (!TryComp(ent.Comp.Harness, out WGProteanHarnessComponent? harness) || harness.Bound
            || !_players.TryGetSessionByEntity(ent.Comp.Host, out var session))
            return;

        args.Handled = true;
        var protean = ent.Owner;
        var harnessUid = ent.Comp.Harness;
        _eui.OpenEui(new WGProteanAskEui(
            Loc.GetString("wg-protean-bind-name"),
            Loc.GetString("wg-protean-bind-body", ("name", Identity.Name(protean, EntityManager, ent.Comp.Host))),
            Loc.GetString("wg-protean-bind-accept"),
            Loc.GetString("wg-protean-bind-decline"),
            accepted =>
            {
                if (!accepted || !TryComp(harnessUid, out WGProteanHarnessComponent? bound) || bound.Host == null)
                    return;

                bound.Bound = true;
                Dirty(harnessUid, bound);
                _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} bound on with its host's consent");
            }), session);
    }

    /// <summary>The worn Protean opens its own suit's window; its host keeps theirs.</summary>
    private void OnSuitAction(Entity<WGProteanWornComponent> ent, ref WGProteanSuitActionEvent args)
    {
        args.Handled = true;
        _ui.OpenUi(ent.Comp.Harness, ModSuitUiKey.Key, ent);
    }

    /// <summary>Both a worn Protean and its host can run the suit.</summary>
    private void OnOperator(Entity<WGProteanHarnessComponent> ent, ref ModSuitOperatorEvent args)
    {
        if (ent.Comp.Host != null && args.User == ent.Comp.Protean)
            args.Allowed = true;
    }

    private void OnHostState(Entity<WGProteanHostComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive && TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            Leave((ent.Comp.Protean, worn), "wg-protean-release-critical");
    }

    private void OnHostDetached(Entity<WGProteanHostComponent> ent, ref PlayerDetachedEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            Leave((ent.Comp.Protean, worn));
    }

    private void OnHostTerminating(Entity<WGProteanHostComponent> ent, ref EntityTerminatingEvent args)
    {
        // When the whole map or grid goes, there is nowhere to let go onto.
        var xform = Transform(ent);
        if (xform.MapUid is not { } map || TerminatingOrDeleted(map)
            || xform.GridUid is { } grid && TerminatingOrDeleted(grid))
            return;

        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn) && !TerminatingOrDeleted(ent.Comp.Protean))
            Leave((ent.Comp.Protean, worn));
    }

    /// <summary>The host's way out: at once while unbound, ten seconds while bound, never if their consent says so.</summary>
    private void OnHarnessVerbs(Entity<WGProteanHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (ent.Comp.Host != args.User || ent.Comp.Protean is not { } protean
            || !TryComp(protean, out WGProteanWearableComponent? wearable)
            || ent.Comp.Bound && _consent.HasConsent(args.User, wearable.BindingConsent))
            return;

        var host = args.User;
        var bound = ent.Comp.Bound;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-tear-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
            Act = () =>
            {
                if (!bound && TryComp(protean, out WGProteanWornComponent? worn))
                {
                    Leave((protean, worn));
                    return;
                }

                _popup.PopupEntity(Loc.GetString("wg-protean-tear-others", ("host", Identity.Entity(host, EntityManager)), ("protean", Identity.Entity(protean, EntityManager))), host);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, host, wearable.TearTime, new WGProteanTearDoAfterEvent(), host)
                {
                    BreakOnDamage = true,
                });
            },
        });
    }

    private void OnTorn(Entity<WGProteanHostComponent> ent, ref WGProteanTearDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            return;

        args.Handled = true;
        Leave((ent.Comp.Protean, worn));
    }

    /// <summary>The host can feed the Protean they wear through its harness.</summary>
    private void OnHostFeeds(Entity<WGProteanHarnessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Host != args.User || ent.Comp.Protean is not { } protean
            || !TryComp(protean, out WGNanomassComponent? nanomass)
            || !_nanomass.Absorbable((protean, nanomass), args.Used))
            return;

        args.Handled = true;
        if (_nanomass.TryAbsorb((protean, nanomass), args.Used, args.User))
            _popup.PopupEntity(Loc.GetString("wg-protean-host-feed", ("item", args.Used)), args.User, args.User);
    }

    private void OnAssistAction(Entity<WGProteanWornComponent> ent, ref WGProteanAssistActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanWearableComponent? wearable))
            return;

        args.Handled = true;
        var host = ent.Comp.Host;
        var (time, line) = args.Assist switch
        {
            WGProteanAssist.Movement => (wearable.MovementTime, "wg-protean-assist-move-others"),
            WGProteanAssist.Medical => (wearable.MedicalTime, "wg-protean-assist-medical-others"),
            _ => (wearable.ConstructionTime, "wg-protean-assist-build-others"),
        };

        var assist = EnsureComp<WGProteanAssistComponent>(host);
        assist.Kind = args.Assist;
        assist.Until = _timing.CurTime + time;
        Dirty(host, assist);
        _speed.RefreshMovementSpeedModifiers(host);

        // One cooldown for all three.
        foreach (var action in ent.Comp.Actions)
        {
            if (TryComp(action, out InstantActionComponent? instant) && instant.Event is WGProteanAssistActionEvent)
                _actions.SetCooldown(action, wearable.AssistCooldown);
        }

        _popup.PopupEntity(Loc.GetString(line, ("protean", Identity.Entity(ent, EntityManager)), ("host", Identity.Entity(host, EntityManager))), host);
    }

    private void OnAssistSpeed(Entity<WGProteanAssistComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Kind == WGProteanAssist.Movement && TryWearable(ent, out var wearable))
            args.ModifySpeed(wearable.MovementSpeed, wearable.MovementSpeed);
    }

    /// <summary>The Protean drives the host's legs and holds their hands still while it does.</summary>
    private void OnAssistInteract(Entity<WGProteanAssistComponent> ent, ref InteractionAttemptEvent args)
    {
        if (ent.Comp.Kind == WGProteanAssist.Movement)
            args.Cancelled = true;
    }

    private void OnAssistHealing(Entity<WGProteanAssistComponent> ent, ref WGHealingDelayEvent args)
    {
        if (ent.Comp.Kind == WGProteanAssist.Medical && TryWearable(ent, out var wearable))
            args.Multiplier *= wearable.MedicalDelay;
    }

    private void OnAssistCarry(Entity<WGProteanAssistComponent> ent, ref ModifyCarryDurationEvent args)
    {
        if (ent.Comp.Kind == WGProteanAssist.Medical && TryWearable(ent, out var wearable))
            args.Multiplier *= wearable.MedicalDelay;
    }

    private void OnAssistTools(Entity<WGProteanAssistComponent> ent, ref Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent args)
    {
        if (ent.Comp.Kind == WGProteanAssist.Construction && TryWearable(ent, out var wearable))
            args.Multiplier = MathF.Max(args.Multiplier, wearable.ConstructionSpeed);
    }

    private bool TryWearable(EntityUid host, out WGProteanWearableComponent wearable)
    {
        wearable = default!;
        return TryComp(host, out WGProteanHostComponent? hosted) && TryComp(hosted.Protean, out wearable!);
    }
}
