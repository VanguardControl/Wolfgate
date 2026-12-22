using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.EUI;
using Content.Server.Mind;
using Content.Server.Resist;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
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
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanControlledSystem _controlled = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWheelSystem _wheels = default!;
    [Dependency] private WGProteanSystem _protean = default!;

    private static readonly TimeSpan ContactInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextContact;

    /// <summary>Worn Proteans whose harness was taken off the host; they let go next update, after the taker's own handling.</summary>
    private readonly HashSet<EntityUid> _taken = new();

    /// <summary>The yes or no window each Protean has open, offer or binding.</summary>
    private readonly Dictionary<EntityUid, WGProteanAskEui> _asks = new();

    /// <summary>When someone who was told no may put the same question, by its title, to the same one again.</summary>
    private readonly Dictionary<(EntityUid Asker, EntityUid Asked, string Title), TimeSpan> _refused = new();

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
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanSlackEvent>(OnWornSlack);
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
        SubscribeLocalEvent<WGProteanHostComponent, ExaminedEvent>(OnHostExamined);
        SubscribeLocalEvent<WGProteanHarnessComponent, ExaminedEvent>(OnHarnessExamined);
        SubscribeLocalEvent<WGProteanHarnessComponent, GetVerbsEvent<Verb>>(OnHarnessVerbs);
        // Before storage, which would otherwise take the material into the harness instead.
        SubscribeLocalEvent<WGProteanHarnessComponent, InteractUsingEvent>(OnHostFeeds, before: new[] { typeof(SharedStorageSystem) });
        SubscribeLocalEvent<WGProteanHarnessComponent, GetVerbsEvent<ActivationVerb>>(OnRiderStorageVerb);
        SubscribeLocalEvent<WGProteanWornComponent, AtmosExposedGetAirEvent>(OnWornAir);
        SubscribeLocalEvent<WGProteanHarnessComponent, GetVerbsEvent<InteractionVerb>>(OnFeedVerb);
        SubscribeLocalEvent<WGProteanHarnessComponent, ModSuitOperatorEvent>(OnOperator);
        SubscribeLocalEvent<WGProteanHostComponent, WGProteanTearDoAfterEvent>(OnTorn);
        SubscribeLocalEvent<WGProteanAssistComponent, RefreshMovementSpeedModifiersEvent>(OnAssistSpeed);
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
            if (now >= assist.MovingUntil)
                ended.Add(uid);
        }

        foreach (var uid in ended)
        {
            EndMovementAssist(uid);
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

            if (TryComp(protean, out WGProteanWornComponent? worn))
                UpdateWorn((protean, worn), wearable);

            var contact = Contact((uid, suit));
            _modSuit.SetBodyStepMultiplier((uid, suit), 1f - wearable.ContactSeal * contact);
            if (harness.Contact == contact && harness.ContactSaving == wearable.ContactSaving)
                continue;

            harness.Contact = contact;
            harness.ContactSaving = wearable.ContactSaving;
            Dirty(uid, harness);
        }
    }

    /// <summary>What a worn Protean pays for an assist that is on, and the host's one warning as it runs low.</summary>
    private void UpdateWorn(Entity<WGProteanWornComponent> ent, WGProteanWearableComponent wearable)
    {
        if (!TryComp(ent, out WGNanomassComponent? nanomass))
            return;

        if (TryComp(ent.Comp.Host, out WGProteanAssistComponent? assist) && assist.Held != null)
            _nanomass.SpendMass((ent.Owner, nanomass), wearable.AssistUpkeep * (float) ContactInterval.TotalSeconds);

        if (!nanomass.Thin)
            ent.Comp.ToldThin = false;

        var low = _nanomass.GetMass(ent) < wearable.HostWarnMass;
        if (low && !ent.Comp.ToldLow && !nanomass.Thin)
            _popup.PopupEntity(Loc.GetString("wg-protean-host-low"), ent.Comp.Host, ent.Comp.Host, PopupType.MediumCaution);
        ent.Comp.ToldLow = low;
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

    /// <summary>Contact shows to the two it concerns: on the harness to either, and on the host to the Protean, which can't see its harness.</summary>
    private void OnHarnessExamined(Entity<WGProteanHarnessComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Protean is { } protean && HasComp<WGProteanWornComponent>(protean)
            && (args.Examiner == protean || args.Examiner == ent.Comp.Host))
            args.PushMarkup(Loc.GetString("wg-protean-contact", ("count", ent.Comp.Contact)));
    }

    private void OnHostExamined(Entity<WGProteanHostComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner == ent.Comp.Protean && TryComp(args.Examiner, out WGProteanWornComponent? worn)
            && TryComp(worn.Harness, out WGProteanHarnessComponent? harness))
            args.PushMarkup(Loc.GetString("wg-protean-contact", ("count", harness.Contact)));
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
                if (accepted)
                    TryWear(protean, host);
            },
            () => _interaction.InRangeUnobstructed(protean, host) ? OfferRefusal(protean, host) : "wg-protean-offer-too-far");
    }

    /// <summary>
    /// Puts a yes or no to someone for the Protean; it can have only one waiting at a time. Whoever asked is told the
    /// answer: the Protean, or its host when the question is put to the Protean. A no can't be asked again for
    /// <see cref="WGProteanWearableComponent.AskAgainDelay"/>. <paramref name="tooLate"/> gives a line to tell them
    /// instead when a yes no longer holds, and then nothing else happens.
    /// </summary>
    private bool TryAsk(EntityUid protean, ICommonSession session, string title, string body, string accept, string decline, Action<bool> answered,
        Func<LocId?>? tooLate = null)
    {
        var asked = session.AttachedEntity ?? EntityUid.Invalid;
        var asker = asked == protean && TryComp(protean, out WGProteanWornComponent? worn) ? worn.Host : protean;
        if (OpenAsk(protean) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-ask-pending"), asker, asker);
            return false;
        }

        var question = (asker, asked, title);
        if (_refused.TryGetValue(question, out var again) && again > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-ask-wait", ("seconds", (int) Math.Ceiling((again - _timing.CurTime).TotalSeconds))), asker, asker);
            return false;
        }

        WGProteanAskEui? eui = null;
        eui = new WGProteanAskEui(title, body, accept, decline, accepted =>
        {
            if (_asks.TryGetValue(protean, out var open) && open == eui)
                _asks.Remove(protean);
            if (TerminatingOrDeleted(protean) || TerminatingOrDeleted(asker) || TerminatingOrDeleted(asked))
                return;

            var late = accepted ? tooLate?.Invoke() : null;
            var line = late is { } told
                ? Loc.GetString(told)
                : Loc.GetString(accepted ? "wg-protean-ask-yes" : "wg-protean-ask-no", ("name", Identity.Entity(asked, EntityManager)));
            _popup.PopupEntity(line, asker, asker, PopupType.Medium);
            if (!accepted)
                Refused(question, CompOrNull<WGProteanWearableComponent>(protean)?.AskAgainDelay ?? TimeSpan.Zero);
            if (late == null)
                answered(accepted);
        });
        _asks[protean] = eui;
        _eui.OpenEui(eui, session);
        return true;
    }

    private void Refused((EntityUid Asker, EntityUid Asked, string Title) question, TimeSpan delay)
    {
        var now = _timing.CurTime;
        foreach (var (old, until) in _refused.ToArray())
        {
            if (until <= now)
                _refused.Remove(old);
        }

        _refused[question] = now + delay;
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
        StopEscaping((protean, worn));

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
            OpenInsideLine((protean, worn), hosted, wearable.InsideLine);
        }

        var wornEvent = new WGProteanWornEvent(host);
        RaiseLocalEvent(protean, ref wornEvent);

        Dirty(protean, worn);
        _popup.PopupEntity(Loc.GetString("wg-protean-worn-others", ("protean", Identity.Entity(protean, EntityManager)), ("host", Identity.Entity(host, EntityManager))), host);
        _sounds.Play(host, WGProteanSound.Wear);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} is now worn by {ToPrettyString(host):host}");
        return true;
    }

    /// <summary>
    /// Climbing out of a bag would put the Protean on the floor still counted as worn, so it can't while it is. It gets
    /// the ability back in <see cref="Leave"/>.
    /// </summary>
    private void StopEscaping(Entity<WGProteanWornComponent> ent)
    {
        if (!TryComp(ent, out CanEscapeInventoryComponent? escape))
            return;

        ent.Comp.ResistTime = escape.BaseResistTime;
        _doAfter.Cancel(escape.DoAfter);
        _actions.RemoveAction(ent.Owner, escape.EscapeCancelAction);
        RemComp<CanEscapeInventoryComponent>(ent);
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

            // A Protean host may be looking through it.
            if (StackHolder(ent.Comp) != null)
                _ui.CloseUi(harnessUid, StorageComponent.StorageUiKey.Key);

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
            // What its wheels hold is off the bar already.
            if (_actions.TryGetActionData(action, out var data) && data.AttachedEntity == ent.Owner)
                _actions.RemoveAction(ent.Owner, action, action: data);
        }

        CloseInsideLine(ent, ent.Comp.Line);

        if (ent.Comp.ResistTime is { } resist && !HasComp<CanEscapeInventoryComponent>(ent))
            AddComp(ent.Owner, new CanEscapeInventoryComponent { BaseResistTime = resist });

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
        _sounds.Play(coords, WGProteanSound.Leave);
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
            Loc.GetString(_protean.HoldsFast(host, protean) ? "wg-protean-bind-body-fast" : "wg-protean-bind-body",
                ("name", Identity.Name(protean, EntityManager, host))),
            Loc.GetString("wg-protean-bind-accept"),
            Loc.GetString("wg-protean-bind-decline"),
            accepted =>
            {
                if (!accepted || !TryComp(harnessUid, out WGProteanHarnessComponent? bound))
                    return;

                bound.Bound = true;
                Dirty(harnessUid, bound);
                _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} bound on to {ToPrettyString(host):host} with their consent");
            },
            () => CanBind(protean, host, harnessUid) ? (LocId?) null : "wg-protean-bind-late");
    }

    /// <summary>Only the host who was asked, still wearing it and still awake.</summary>
    private bool CanBind(EntityUid protean, EntityUid host, EntityUid harness)
    {
        return TryComp(protean, out WGProteanWornComponent? worn) && worn.Host == host && worn.Harness == harness
            && TryComp(harness, out WGProteanHarnessComponent? held) && held.Host == host && !held.Bound
            && _mobState.IsAlive(host);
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
        {
            _actions.RemoveAction(host, hosted.OfferAction);
            CloseInsideLine(host, hosted.Line);
        }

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
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(last.Actor):actor} took {(harness.Bound ? "bound " : "")}{ToPrettyString(ent.Comp.Protean):player} off {ToPrettyString(ent.Owner):host}");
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
            || held.Bound && _protean.HoldsFast(args.User, protean))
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

    /// <summary>
    /// A Protean host's harness opens its rider's storage too, for whoever could open its own. The rider's harness is
    /// looked for again on the click, since it may have left while the menu was open.
    /// </summary>
    private void OnRiderStorageVerb(Entity<WGProteanHarnessComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Protean is not { } host
            || _controlled.RiderHarness(host) is not { } ridden)
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("wg-protean-rider-storage-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/open.svg.192dpi.png")),
            Act = () =>
            {
                if (_controlled.RiderHarness(host) == ridden)
                    _storage.OpenStorageUI(ridden, user, silent: false);
            },
        });
    }

    /// <summary>A worn Protean is wherever its host is, so it is in the host's air: a mech's, a cryo pod's, a locker's.</summary>
    private void OnWornAir(Entity<WGProteanWornComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || TerminatingOrDeleted(ent.Comp.Host))
            return;

        args.Gas = _atmos.GetContainingMixture(ent.Comp.Host, excite: args.Excite);
        args.Handled = true;
    }

    private void OnTorn(Entity<WGProteanHostComponent> ent, ref WGProteanTearDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn))
            return;

        args.Handled = true;
        Leave((ent.Comp.Protean, worn));
    }

    /// <summary>The Protean a user wears through this harness, its own rider for a Protean host, if it could absorb the item.</summary>
    private Entity<WGNanomassComponent>? Eater(Entity<WGProteanHarnessComponent> ent, EntityUid user, EntityUid item)
    {
        return WornThrough(ent, user) is { } protean
               && TryComp(protean, out WGNanomassComponent? nanomass)
               && _nanomass.Absorbable((protean, nanomass), item)
            ? (protean, nanomass)
            : null;
    }

    /// <summary>
    /// The host feeds the Protean they wear by clicking its harness with raw material, over the same do-after as any
    /// feeding. Anything else goes on to the harness: a module is fitted, the rest is stored.
    /// </summary>
    private void OnHostFeeds(Entity<WGProteanHarnessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tags.HasAnyTag(args.Used, ent.Comp.ClickFed)
            || Eater(ent, args.User, args.Used) is not { } eater)
            return;

        args.Handled = true;
        _nanomass.StartAbsorb(eater, args.Used, args.User, ent);
    }

    /// <summary>The host's way to feed it whatever else it can absorb, from their active hand.</summary>
    private void OnFeedVerb(Entity<WGProteanHarnessComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using is not { } item
            || Eater(ent, args.User, item) is not { } eater)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-protean-feed-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () => _nanomass.StartAbsorb(eater, item, user, ent),
        });
    }

    private void OnAssistAction(Entity<WGProteanWornComponent> ent, ref WGProteanAssistActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out WGProteanWearableComponent? wearable))
            return;

        var host = ent.Comp.Host;
        string line;
        if (args.Assist == WGProteanAssist.Movement)
        {
            if (_timing.CurTime < wearable.NextAssist)
                return;

            var moving = EnsureComp<WGProteanAssistComponent>(host);
            moving.MovingUntil = _timing.CurTime + wearable.MovementTime;
            Dirty(host, moving);
            _speed.RefreshMovementSpeedModifiers(host);

            wearable.NextAssist = _timing.CurTime + wearable.AssistCooldown;
            SetAssistCooldown(ent, wearable);
            line = "wg-protean-assist-move-others";
        }
        else if (CompOrNull<WGProteanAssistComponent>(host)?.Held == args.Assist)
        {
            args.Handled = true;
            EndHeldAssist(ent);
            return;
        }
        else if (TryComp(ent, out WGNanomassComponent? nanomass) && nanomass.Thin)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-not-enough"), ent, ent);
            return;
        }
        else
        {
            var held = EnsureComp<WGProteanAssistComponent>(host);
            held.Held = args.Assist;
            Dirty(host, held);
            ShowHeldAssist(ent, args.Assist);
            line = args.Assist == WGProteanAssist.Medical ? "wg-protean-assist-medical-others" : "wg-protean-assist-build-others";
        }

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(line, ("protean", Identity.Entity(ent, EntityManager)), ("host", Identity.Entity(host, EntityManager))), host);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} used its {args.Assist} assist on {ToPrettyString(host):host}");
    }

    /// <summary>Running thin switches the medical or construction assist off.</summary>
    private void OnWornSlack(Entity<WGProteanWornComponent> ent, ref WGProteanSlackEvent args)
    {
        if (args.DropPlates)
            EndHeldAssist(ent);
    }

    private void EndHeldAssist(Entity<WGProteanWornComponent> ent)
    {
        if (!TryComp(ent.Comp.Host, out WGProteanAssistComponent? assist) || assist.Held == null)
            return;

        assist.Held = null;
        Dirty(ent.Comp.Host, assist);
        ShowHeldAssist(ent, null);
        if (assist.MovingUntil == null)
            RemComp<WGProteanAssistComponent>(ent.Comp.Host);
    }

    private void EndMovementAssist(EntityUid host)
    {
        if (!TryComp(host, out WGProteanAssistComponent? assist))
            return;

        assist.MovingUntil = null;
        Dirty(host, assist);
        if (assist.Held == null)
            RemComp<WGProteanAssistComponent>(host);
        _speed.RefreshMovementSpeedModifiers(host);
    }

    /// <summary>Lights the action of the assist that is on, and no other.</summary>
    private void ShowHeldAssist(Entity<WGProteanWornComponent> ent, WGProteanAssist? held)
    {
        foreach (var action in ent.Comp.Actions)
        {
            if (TryComp(action, out InstantActionComponent? instant) && instant.Event is WGProteanAssistActionEvent assist)
                _actions.SetToggled(action, assist.Assist == held);
        }

        _wheels.ShowLit(ent.Comp);
    }

    /// <summary>The movement assist's cooldown, kept on the Protean so it carries over to its next wearing.</summary>
    private void SetAssistCooldown(Entity<WGProteanWornComponent> ent, WGProteanWearableComponent wearable)
    {
        if (_timing.CurTime >= wearable.NextAssist)
            return;

        foreach (var action in ent.Comp.Actions)
        {
            if (TryComp(action, out InstantActionComponent? instant)
                && instant.Event is WGProteanAssistActionEvent { Assist: WGProteanAssist.Movement })
                _actions.SetCooldown(action, wearable.NextAssist - wearable.AssistCooldown, wearable.NextAssist);
        }
    }

    private void OnAssistSpeed(Entity<WGProteanAssistComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.MovingUntil != null && TryWearable(ent, out var wearable))
            args.ModifySpeed(wearable.MovementSpeed, wearable.MovementSpeed);
    }

    private void OnAssistHealing(Entity<WGProteanAssistComponent> ent, ref WGHealingDelayEvent args)
    {
        if (ent.Comp.Held == WGProteanAssist.Medical && TryWearable(ent, out var wearable))
            args.Multiplier *= wearable.MedicalDelay;
    }

    private void OnAssistCarry(Entity<WGProteanAssistComponent> ent, ref ModifyCarryDurationEvent args)
    {
        if (ent.Comp.Held == WGProteanAssist.Medical && TryWearable(ent, out var wearable))
            args.Multiplier *= wearable.MedicalDelay;
    }

    private void OnAssistTools(Entity<WGProteanAssistComponent> ent, ref Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent args)
    {
        if (ent.Comp.Held == WGProteanAssist.Construction && TryWearable(ent, out var wearable))
            args.Multiplier = MathF.Max(args.Multiplier, wearable.ConstructionSpeed);
    }

    private bool TryWearable(EntityUid host, out WGProteanWearableComponent wearable)
    {
        wearable = default!;
        return TryComp(host, out WGProteanHostComponent? hosted) && TryComp(hosted.Protean, out wearable!);
    }
}
