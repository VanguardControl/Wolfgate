using System.Linq;
using Content.Server.EUI;
using Content.Server.Mind;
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
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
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
/// tear free unless their consent toggle says otherwise. A Protean can carry one rider, inside its own harness.
/// </summary>
public sealed partial class WGProteanWornSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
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

    /// <summary>Worn Proteans whose harness was taken off the host; they let go next update, after the taker's own handling.</summary>
    private readonly HashSet<EntityUid> _taken = new();

    /// <summary>The yes or no window each Protean has open, offer or binding.</summary>
    private readonly Dictionary<EntityUid, WGProteanAskEui> _asks = new();

    /// <summary>The last one to try taking something off a host, for the admin log.</summary>
    private (EntityUid Host, EntityUid Actor, GameTick Tick)? _lastUnequip;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWearableComponent, GetVerbsEvent<InnateVerb>>(OnOfferVerb);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanLeaveActionEvent>(OnLeaveAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanBindActionEvent>(OnBindAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanSuitActionEvent>(OnSuitAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanAssistActionEvent>(OnAssistAction);
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanCollapsingEvent>(OnCollapsing);
        SubscribeLocalEvent<WGProteanWornComponent, PlayerDetachedEvent>(OnWornDetached);
        // Before minds react to the deletion, so a Protean driving its host is back in its own body first.
        SubscribeLocalEvent<WGProteanWornComponent, EntityTerminatingEvent>(OnWornTerminating, before: new[] { typeof(MindSystem) });
        SubscribeLocalEvent<WGProteanHostComponent, MobStateChangedEvent>(OnHostState);
        SubscribeLocalEvent<WGProteanHostComponent, PlayerDetachedEvent>(OnHostDetached);
        SubscribeLocalEvent<WGProteanHostComponent, EntityTerminatingEvent>(OnHostTerminating, before: new[] { typeof(MindSystem) });
        SubscribeLocalEvent<WGProteanHostComponent, WGProteanCollapsingEvent>(OnHostCollapsing);
        SubscribeLocalEvent<WGProteanHarnessComponent, EntityTerminatingEvent>(OnHarnessTerminating, before: new[] { typeof(MindSystem) });
        SubscribeLocalEvent<WGProteanHostComponent, IsUnequippingAttemptEvent>(OnHostUnequipAttempt);
        SubscribeLocalEvent<WGProteanHostComponent, DidUnequipEvent>(OnHostUnequipped);
        SubscribeLocalEvent<WGProteanHarnessComponent, GetVerbsEvent<Verb>>(OnHarnessVerbs);
        // Before storage, which would otherwise take the material into the harness instead.
        SubscribeLocalEvent<WGProteanHarnessComponent, InteractUsingEvent>(OnHostFeeds, before: new[] { typeof(SharedStorageSystem) });
        SubscribeLocalEvent<WGProteanHarnessComponent, ModSuitOperatorEvent>(OnOperator);
        SubscribeLocalEvent<WGProteanHostComponent, WGProteanTearDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGProteanAssistComponent, RefreshMovementSpeedModifiersEvent>(OnAssistSpeed);
        SubscribeLocalEvent<WGProteanAssistComponent, InteractionAttemptEvent>(OnAssistInteract);
        SubscribeLocalEvent<WGProteanAssistComponent, WGHealingDelayEvent>(OnAssistHealing);
        SubscribeLocalEvent<WGProteanAssistComponent, ModifyCarryDurationEvent>(OnAssistCarry);
        SubscribeLocalEvent<WGProteanAssistComponent, Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent>(OnAssistTools);
        InitializeControl();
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

        if (_taken.Count > 0)
        {
            var taken = _taken.ToArray();
            _taken.Clear();
            foreach (var uid in taken)
            {
                if (!TerminatingOrDeleted(uid) && TryComp(uid, out WGProteanWornComponent? worn))
                    Leave((uid, worn));
            }
        }

        UpdateControl(now);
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
            if (harness.Contact == contact && harness.ContactSaving == wearable.ContactSaving)
                continue;

            harness.Contact = contact;
            harness.ContactSaving = wearable.ContactSaving;
            Dirty(uid, harness);
        }
    }

    /// <summary>
    /// Slots a worn Protean covers with nothing of its host's under it: deployed plates that stashed nothing, and a
    /// weave. A Protean in its own plates has no contact.
    /// </summary>
    public int Contact(Entity<ModSuitComponent> suit)
    {
        if (!TryComp(suit, out WGProteanHarnessComponent? harness) || harness.Host == null)
            return 0;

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
        if (protean == host || HasComp<WGProteanWornComponent>(protean) || HasComp<WGProteanHostComponent>(host))
            return "wg-protean-shift-busy";

        // One level only: a Protean carrying a rider can't be worn, and a worn one can't carry.
        if (HasComp<WGProteanHostComponent>(protean))
            return "wg-protean-stack-carrying";

        if (_harness.GetHarness(protean) is not { } harness
            || harness.Comp2.State != ModSuitState.Inactive
            || _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any())
            return "wg-protean-shift-busy";

        if (IsProteanHost(host))
        {
            if (HasComp<WGProteanWornComponent>(host))
                return "wg-protean-stack-worn";

            return HasComp<WGProteanDormantComponent>(host) || _harness.GetHarness(host) == null
                ? "wg-protean-offer-no-room"
                : null;
        }

        return _inventory.HasSlot(host, WGProteanHarnessSystem.BackSlot)
               && !_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out _)
            ? null
            : "wg-protean-offer-no-room";
    }

    /// <summary>
    /// Whether this host is a Protean. Its back holds its own harness, so a rider's harness rides inside that one, with
    /// no plates or weave on the host.
    /// </summary>
    private bool IsProteanHost(EntityUid host)
    {
        return HasComp<WGProteanComponent>(host);
    }

    /// <summary>
    /// The Protean a host wears through this harness: the harness's own Protean on a host's back, or the rider in a
    /// Protean host's own harness.
    /// </summary>
    private EntityUid? WornThrough(Entity<WGProteanHarnessComponent> harness, EntityUid user)
    {
        if (harness.Comp.Host == user)
            return harness.Comp.Protean;

        return harness.Comp.Protean == user && TryComp(user, out WGProteanHostComponent? carrying) ? carrying.Protean : null;
    }

    private void Offer(EntityUid protean, EntityUid host, ICommonSession session)
    {
        var name = Identity.Name(protean, EntityManager, host);
        TryAsk(protean, session,
            Loc.GetString("wg-protean-offer-title"),
            Loc.GetString("wg-protean-offer-body", ("name", name)),
            Loc.GetString("wg-protean-offer-accept"),
            Loc.GetString("wg-protean-offer-decline"),
            accepted =>
            {
                if (accepted && Exists(protean) && Exists(host) && _interaction.InRangeUnobstructed(protean, host))
                    TryWear(protean, host);
            });
    }

    /// <summary>Puts a yes or no to someone for the Protean; it can have only one waiting at a time.</summary>
    private bool TryAsk(EntityUid protean, ICommonSession session, string title, string body, string accept, string decline, Action<bool> answered)
    {
        if (OpenAsk(protean) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-ask-pending"), protean, protean);
            return false;
        }

        WGProteanAskEui? eui = null;
        eui = new WGProteanAskEui(title, body, accept, decline, accepted =>
        {
            if (_asks.TryGetValue(protean, out var open) && open == eui)
                _asks.Remove(protean);
            answered(accepted);
        });
        _asks[protean] = eui;
        _eui.OpenEui(eui, session);
        return true;
    }

    /// <summary>The Protean's window still waiting for an answer, if any.</summary>
    internal WGProteanAskEui? OpenAsk(EntityUid protean)
    {
        return _asks.TryGetValue(protean, out var open) && !open.IsShutDown ? open : null;
    }

    /// <summary>Puts the Protean on the host's back, inside its harness; on a Protean host, inside the host's own harness.</summary>
    public bool TryWear(EntityUid protean, EntityUid host)
    {
        if (OfferRefusal(protean, host) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), protean, protean);
            return false;
        }

        var harness = _harness.GetHarness(protean)!.Value;
        var stacked = IsProteanHost(host);
        var worn = new WGProteanWornComponent { Host = host, Harness = harness };
        AddComp(protean, worn);

        harness.Comp1.Moving = true;
        _inventory.TryUnequip(protean, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        var equipped = stacked
            ? _harness.GetHarness(host) is { } carrier
              && _container.Insert(harness.Owner, _container.EnsureContainer<ContainerSlot>(carrier, WGProteanWornComponent.StackContainer), force: true)
            : _inventory.TryEquip(host, harness, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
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
        var hosted = new WGProteanHostComponent { Protean = protean };
        AddComp(host, hosted);

        if (!stacked && !_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.WeaveSlot, out _))
            worn.HostWeave = _harness.GrowWeave(protean, host);

        if (TryComp(protean, out WGProteanWearableComponent? wearable))
        {
            foreach (var proto in wearable.WornActions)
            {
                EntityUid? action = null;
                if (_actions.AddAction(protean, ref action, proto) && action is { } added)
                    worn.Actions.Add(added);
            }

            SetAssistCooldown((protean, worn), wearable);
            _actions.AddAction(host, ref hosted.OfferAction, wearable.ControlOfferAction);
        }

        var wornEvent = new WGProteanWornEvent(host);
        RaiseLocalEvent(protean, ref wornEvent);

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
        _taken.Remove(ent);
        ReleaseHost(host);

        // The host's place on the map, not in it: while the Protean rides, everything near it is inside something.
        var coords = _transform.ToCoordinates(_transform.GetMapCoordinates(TerminatingOrDeleted(host) ? harnessUid : host));
        if (TryComp(harnessUid, out WGProteanHarnessComponent? harness) && TryComp(harnessUid, out ModSuitComponent? suit))
        {
            if (suit.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate((harnessUid, suit), true);
            _modSuit.RetractAll((harnessUid, suit));

            harness.Moving = true;
            if (_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var back) && back == harnessUid)
                _inventory.TryUnequip(host, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
            else if (_container.TryGetContainingContainer(harnessUid, out var holder))
                _container.Remove(harnessUid, holder, force: true, destination: coords); // In a Protean host's harness, or taken off the host into someone's hands.
            harness.Host = null;
            harness.Bound = false;
            Dirty(harnessUid, harness);
        }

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
            // Whatever it put on its own back while riding goes into the harness, or at its feet.
            if (_inventory.TryGetSlotEntity(ent, WGProteanHarnessSystem.BackSlot, out var bag) && bag != harnessUid
                && _inventory.TryUnequip(ent, WGProteanHarnessSystem.BackSlot, out var removed, silent: true, force: true))
                _harness.Stow(ent, harnessUid, removed.Value);

            if (!_inventory.TryEquip(ent, harnessUid, WGProteanHarnessSystem.BackSlot, silent: true, force: true))
                Log.Error($"{ToPrettyString(ent.Owner)} could not put its harness {ToPrettyString(harnessUid)} back on after leaving {ToPrettyString(host)}");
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
            || !_mobState.IsAlive(ent.Comp.Host)
            || !_players.TryGetSessionByEntity(ent.Comp.Host, out var session))
            return;

        args.Handled = true;
        var protean = ent.Owner;
        var host = ent.Comp.Host;
        var harnessUid = ent.Comp.Harness;
        TryAsk(protean, session,
            Loc.GetString("wg-protean-bind-name"),
            Loc.GetString("wg-protean-bind-body", ("name", Identity.Name(protean, EntityManager, host))),
            Loc.GetString("wg-protean-bind-accept"),
            Loc.GetString("wg-protean-bind-decline"),
            accepted =>
            {
                // Only the host who was asked, still wearing it and still awake.
                if (!accepted
                    || !TryComp(protean, out WGProteanWornComponent? worn) || worn.Host != host || worn.Harness != harnessUid
                    || !TryComp(harnessUid, out WGProteanHarnessComponent? bound) || bound.Host != host || bound.Bound
                    || !_mobState.IsAlive(host))
                    return;

                bound.Bound = true;
                Dirty(harnessUid, bound);
                _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} bound on to {ToPrettyString(host):host} with their consent");
            });
    }

    /// <summary>
    /// The worn Protean opens the window of the suit its host wears: its own, or a Protean host's, since its own
    /// plates stay in while it rides one.
    /// </summary>
    private void OnSuitAction(Entity<WGProteanWornComponent> ent, ref WGProteanSuitActionEvent args)
    {
        args.Handled = true;
        var suit = IsProteanHost(ent.Comp.Host) && _harness.GetHarness(ent.Comp.Host) is { } carrier ? carrier.Owner : ent.Comp.Harness;
        _ui.OpenUi(suit, ModSuitUiKey.Key, ent);
    }

    /// <summary>Both a worn Protean and its host can run the suit; a Protean host's rider can run the host's.</summary>
    private void OnOperator(Entity<WGProteanHarnessComponent> ent, ref ModSuitOperatorEvent args)
    {
        if (ent.Comp.Host != null && args.User == ent.Comp.Protean
            || TryComp(ent.Comp.Protean, out WGProteanHostComponent? carrying) && carrying.Protean == args.User)
            args.Allowed = true;
    }

    /// <summary>
    /// A host who goes under can no longer say no, so the binding lets go; the Protean stays on and the suit stays
    /// sealed, since pulling the plates could kill them in vacuum.
    /// </summary>
    private void OnHostState(Entity<WGProteanHostComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive && TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            Unbind((ent.Comp.Protean, worn), "wg-protean-release-critical");
    }

    private void OnHostDetached(Entity<WGProteanHostComponent> ent, ref PlayerDetachedEvent args)
    {
        // Players move in and out of a body the Protean drives; that isn't the host leaving.
        if (HasComp<WGProteanControlledComponent>(ent))
            return;

        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            Unbind((ent.Comp.Protean, worn), "wg-protean-release-gone");
    }

    /// <summary>A worn Protean whose player is gone can't keep anyone bound.</summary>
    private void OnWornDetached(Entity<WGProteanWornComponent> ent, ref PlayerDetachedEvent args)
    {
        // A player who moved into their sludge pet, or into the host's body, hasn't left.
        if (TryComp(ent, out WGProteanPetsComponent? pets) && pets.Pet is { } pet && HasComp<VisitingMindComponent>(pet)
            || TryComp(ent.Comp.Host, out WGProteanControlledComponent? controlled) && controlled.Protean == ent.Owner)
            return;

        Unbind(ent);
    }

    /// <summary>Clears the binding and leaves the Protean worn.</summary>
    private void Unbind(Entity<WGProteanWornComponent> ent, LocId? message = null)
    {
        if (!TryComp(ent.Comp.Harness, out WGProteanHarnessComponent? harness) || !harness.Bound)
            return;

        harness.Bound = false;
        Dirty(ent.Comp.Harness, harness);
        if (message is { } line)
            _popup.PopupEntity(Loc.GetString(line), ent, ent, PopupType.MediumCaution);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} was unbound from {ToPrettyString(ent.Comp.Host):host}");
    }

    /// <summary>Collapsing inside the rider container would leave the seed in the harness, so the Protean lets go first.</summary>
    private void OnCollapsing(Entity<WGProteanWornComponent> ent, ref WGProteanCollapsingEvent args)
    {
        Leave(ent);
    }

    /// <summary>A Protean host collapsing puts its rider down first, standing in its own harness beside the seed.</summary>
    private void OnHostCollapsing(Entity<WGProteanHostComponent> ent, ref WGProteanCollapsingEvent args)
    {
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            Leave((ent.Comp.Protean, worn));
    }

    /// <summary>A worn Protean deleted outright takes its harness with it and leaves its host as they were.</summary>
    private void OnWornTerminating(Entity<WGProteanWornComponent> ent, ref EntityTerminatingEvent args)
    {
        _taken.Remove(ent);
        var host = ent.Comp.Host;
        var harnessUid = ent.Comp.Harness;
        if (TerminatingOrDeleted(host))
            return;

        ReleaseHost(host);
        if (ent.Comp.HostWeave is { } weave && !TerminatingOrDeleted(weave))
        {
            _inventory.TryUnequip(host, WGProteanHarnessSystem.WeaveSlot, silent: true, force: true);
            QueueDel(weave);
        }

        if (TerminatingOrDeleted(harnessUid) || !TryComp(harnessUid, out WGProteanHarnessComponent? harness))
            return;

        // Retracting gives the host back whatever the plates stashed.
        if (TryComp(harnessUid, out ModSuitComponent? suit))
        {
            if (suit.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate((harnessUid, suit), true);
            _modSuit.RetractAll((harnessUid, suit));
        }

        harness.Moving = true;
        if (_inventory.TryGetSlotEntity(host, WGProteanHarnessSystem.BackSlot, out var back) && back == harnessUid)
            _inventory.TryUnequip(host, WGProteanHarnessSystem.BackSlot, silent: true, force: true);
        harness.Host = null;
        harness.Bound = false;
        QueueDel(harnessUid);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} was deleted while worn by {ToPrettyString(host):host}");
    }

    /// <summary>Takes the host's side of the wearing off them, assists included.</summary>
    private void ReleaseHost(EntityUid host)
    {
        EndControl(host);
        if (TryComp(host, out WGProteanHostComponent? hosted))
            _actions.RemoveAction(host, hosted.OfferAction);
        RemComp<WGProteanHostComponent>(host);
        if (RemComp<WGProteanAssistComponent>(host))
            _speed.RefreshMovementSpeedModifiers(host);
    }

    private void OnHostUnequipAttempt(Entity<WGProteanHostComponent> ent, ref IsUnequippingAttemptEvent args)
    {
        _lastUnequip = (ent.Owner, args.Unequipee, _timing.CurTick);
    }

    /// <summary>
    /// The harness came off the host some other way than the Protean letting go: stripped, or taken off while unbound.
    /// The Protean lets go next update, so whoever took it finishes first and the harness then goes back on it.
    /// </summary>
    private void OnHostUnequipped(Entity<WGProteanHostComponent> ent, ref DidUnequipEvent args)
    {
        // A Protean host's own harness forced off goes to be deleted: its rider gets out now, before that. A host being
        // deleted with its map has let go already, or has nowhere to.
        if (TryComp(ent.Comp.Protean, out WGProteanWornComponent? carried) && StackHolder(carried) == args.Equipment)
        {
            if (!TerminatingOrDeleted(ent) && !TerminatingOrDeleted(ent.Comp.Protean))
                Leave((ent.Comp.Protean, carried));
            return;
        }

        if (!TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn) || args.Equipment != worn.Harness
            || !TryComp(worn.Harness, out WGProteanHarnessComponent? harness) || harness.Moving)
            return;

        _taken.Add(ent.Comp.Protean);
        if (_lastUnequip is { } last && last.Host == ent.Owner && last.Tick == _timing.CurTick)
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(last.Actor):actor} took {ToPrettyString(ent.Comp.Protean):player} off {ToPrettyString(ent.Owner):host}");
        else
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Comp.Protean):player}'s harness was forced off {ToPrettyString(ent.Owner):host}");
    }

    private void OnHostTerminating(Entity<WGProteanHostComponent> ent, ref EntityTerminatingEvent args)
    {
        if (HasGround(ent) && TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn) && !TerminatingOrDeleted(ent.Comp.Protean))
            Leave((ent.Comp.Protean, worn));
    }

    /// <summary>A Protean host's harness deleted on its own lets its rider out first.</summary>
    private void OnHarnessTerminating(Entity<WGProteanHarnessComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_container.TryGetContainer(ent, WGProteanWornComponent.StackContainer, out var stack)
            || stack.ContainedEntities.Count == 0
            || !TryComp(stack.ContainedEntities[0], out WGProteanHarnessComponent? riding)
            || riding.Protean is not { } rider || TerminatingOrDeleted(rider)
            || !TryComp(rider, out WGProteanWornComponent? worn)
            || !HasGround(ent))
            return;

        Leave((rider, worn));
    }

    /// <summary>False while the map or grid under it is going, when there is nowhere to let go onto.</summary>
    private bool HasGround(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.MapUid is { } map && !TerminatingOrDeleted(map)
            && (xform.GridUid is not { } grid || !TerminatingOrDeleted(grid));
    }

    /// <summary>The Protean host's harness a rider's harness sits in, if it rides a Protean.</summary>
    private EntityUid? StackHolder(WGProteanWornComponent worn)
    {
        return _container.TryGetContainingContainer(worn.Harness, out var holder) && holder.ID == WGProteanWornComponent.StackContainer
            ? holder.Owner
            : null;
    }

    /// <summary>The host's way out: at once while unbound, ten seconds while bound, never if their consent says so.</summary>
    private void OnHarnessVerbs(Entity<WGProteanHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (WornThrough(ent, args.User) is not { } protean
            || !TryComp(protean, out WGProteanWearableComponent? wearable)
            || !TryComp(protean, out WGProteanWornComponent? riding)
            || !TryComp(riding.Harness, out WGProteanHarnessComponent? held)
            || held.Bound && _consent.HasConsent(args.User, wearable.BindingConsent))
            return;

        var host = args.User;
        var bound = held.Bound;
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

    /// <summary>
    /// The host can feed the Protean they wear through the harness on their back, over the same do-after as any
    /// feeding; a Protean host feeds its rider through its own harness.
    /// </summary>
    private void OnHostFeeds(Entity<WGProteanHarnessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || WornThrough(ent, args.User) is not { } protean
            || !TryComp(protean, out WGNanomassComponent? nanomass)
            || !_nanomass.Absorbable((protean, nanomass), args.Used))
            return;

        args.Handled = true;
        if (_nanomass.StartAbsorb((protean, nanomass), args.Used, args.User, ent))
            _popup.PopupEntity(Loc.GetString("wg-protean-host-feed", ("item", args.Used)), args.User, args.User);
    }

    private void OnAssistAction(Entity<WGProteanWornComponent> ent, ref WGProteanAssistActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanWearableComponent? wearable) || _timing.CurTime < wearable.NextAssist)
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

        wearable.NextAssist = _timing.CurTime + wearable.AssistCooldown;
        SetAssistCooldown(ent, wearable);

        _popup.PopupEntity(Loc.GetString(line, ("protean", Identity.Entity(ent, EntityManager)), ("host", Identity.Entity(host, EntityManager))), host);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} used its {args.Assist} assist on {ToPrettyString(host):host}");
    }

    /// <summary>One cooldown for all three assists, kept on the Protean so it carries over to its next wearing.</summary>
    private void SetAssistCooldown(Entity<WGProteanWornComponent> ent, WGProteanWearableComponent wearable)
    {
        if (_timing.CurTime >= wearable.NextAssist)
            return;

        foreach (var action in ent.Comp.Actions)
        {
            if (TryComp(action, out InstantActionComponent? instant) && instant.Event is WGProteanAssistActionEvent)
                _actions.SetCooldown(action, wearable.NextAssist - wearable.AssistCooldown, wearable.NextAssist);
        }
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
