using System.Linq;
using System.Numerics;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Mind;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean's sludge pet (<see cref="WGProteanPetsComponent"/>): a share of its mass split off as a small mob that
/// follows it, worn or not, and costs upkeep while it is out. The same action splits it off and calls it back. Recalled, it rolls back and rejoins, or dissolves where it
/// is after a delay; running thin, collapsing or being deleted dissolves it too. Its mass spills as slurry if it is
/// destroyed or has nowhere to go, and whatever it held or wore drops where it was however it ends.
/// <para>
/// Focus is <see cref="MindSystem.Visit"/>: the mind stays owned by the Protean's body and the player's session moves
/// to the pet. A pet that ends for any reason un-visits before the mind system sees it go, so the player always comes
/// home and the body is never left without its mind. The body collapsing or being deleted ends the pet first, so the
/// normal rules for the body then put the player in the seed or a ghost.
/// </para>
/// </summary>
public sealed partial class WGProteanPetSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanLookSystem _look = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWornSystem _worn = default!;

    private const string FollowCloseRange = "FollowCloseRange";
    private const string FollowRange = "FollowRange";

    /// <summary>How close a recalled pet rolls up to its Protean.</summary>
    private const float RecallCloseRange = 0.4f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanPetsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanPetsComponent, WGProteanPetSplitActionEvent>(OnSplit);
        SubscribeLocalEvent<WGProteanPetsComponent, WGProteanPetFocusActionEvent>(OnFocus);
        SubscribeLocalEvent<WGProteanPetsComponent, WGProteanCollapsingEvent>(OnCollapsing);
        // Before the mind system moves a visiting mind into whatever it is visiting, so the player is not left in the pet.
        SubscribeLocalEvent<WGProteanPetsComponent, EntityTerminatingEvent>(OnProteanTerminating, before: [typeof(MindSystem)]);
        SubscribeLocalEvent<WGProteanPetComponent, WGProteanPetReturnActionEvent>(OnReturn);
        SubscribeLocalEvent<WGProteanPetComponent, WGProteanPetSpeechActionEvent>(OnSpeech);
        SubscribeLocalEvent<WGProteanPetComponent, PlayerAttachedEvent>(OnPetAttached);
        SubscribeLocalEvent<WGProteanPetComponent, PlayerDetachedEvent>(OnPetDetached);
        // Also before the mind system, which would take a mind still visiting the pet out of the Protean's body.
        SubscribeLocalEvent<WGProteanPetComponent, EntityTerminatingEvent>(OnPetTerminating, before: [typeof(MindSystem)]);
    }

    private void OnMapInit(Entity<WGProteanPetsComponent> ent, ref MapInitEvent args)
    {
        foreach (var proto in ent.Comp.Actions)
        {
            EntityUid? action = null;
            if (_actions.AddAction(ent, ref action, proto) && action is { } added)
                ent.Comp.ActionEntities.Add(added);
        }

        ShowActions(ent);
    }

    /// <summary>Lights and renames the action that splits off a pet while one is out, and keeps the rest on the bar only then.</summary>
    private void ShowActions(Entity<WGProteanPetsComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        var isOut = GetPet(ent, ent.Comp) != null;
        foreach (var action in ent.Comp.ActionEntities)
        {
            if (!_actions.TryGetActionData(action, out var data))
                continue;

            if (Prototype(action) is { } proto && proto.ID == ent.Comp.SplitAction.Id)
            {
                _actions.SetToggled(action, isOut);
                _meta.SetEntityName(action, isOut ? Loc.GetString("wg-protean-pet-back-name") : proto.Name);
                _meta.SetEntityDescription(action, isOut ? Loc.GetString("wg-protean-pet-back-desc") : proto.Description);
                continue;
            }

            if (isOut == (data.AttachedEntity == ent.Owner))
                continue;

            if (isOut)
                _actions.AddActionDirect(ent, action, action: data);
            else
                _actions.RemoveAction(ent, action, action: data);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGProteanPetComponent>();
        while (query.MoveNext(out var uid, out var pet))
        {
            UpdatePet((uid, pet), now);
        }
    }

    /// <summary>The pet out for this Protean, if it still exists.</summary>
    public EntityUid? GetPet(EntityUid protean, WGProteanPetsComponent? pets = null)
    {
        if (!Resolve(protean, ref pets, false) || pets.Pet is not { } pet)
            return null;

        return TerminatingOrDeleted(pet) ? null : pet;
    }

    /// <summary>What the pet follows: the host a worn Protean rides, else the Protean.</summary>
    private EntityUid Anchor(EntityUid protean)
    {
        return TryComp(protean, out WGProteanWornComponent? worn) && !TerminatingOrDeleted(worn.Host) ? worn.Host : protean;
    }

    /// <summary>Charges upkeep, keeps the pet following, and dissolves it when it is lost, recalled or starved.</summary>
    private void UpdatePet(Entity<WGProteanPetComponent> ent, TimeSpan now)
    {
        if (TerminatingOrDeleted(ent))
            return;

        var protean = ent.Comp.Protean;
        if (TerminatingOrDeleted(protean)
            || !TryComp(protean, out WGProteanPetsComponent? pets)
            || pets.Pet != ent.Owner
            || HasComp<WGProteanDormantComponent>(protean))
        {
            Dissolve(ent, false);
            return;
        }

        var anchor = Anchor(protean);
        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.GetMapCoordinates(anchor);
        var distance = (there.Position - here.Position).Length();
        if (here.MapId != there.MapId || distance > pets.LeashRange)
        {
            Dissolve(ent, true);
            return;
        }

        if (ent.Comp.RecallAt is { } recallAt && (distance <= pets.RejoinReach || now >= recallAt))
        {
            Dissolve(ent, true);
            return;
        }

        if (now >= ent.Comp.NextUpkeep)
        {
            ent.Comp.NextUpkeep = now + pets.UpkeepInterval;
            _nanomass.SpendMass(protean, pets.Upkeep * (float) pets.UpkeepInterval.TotalSeconds);
            if (TryComp(protean, out WGNanomassComponent? nanomass) && nanomass.Thin)
            {
                // A player focused on the pet is back in the body before they're told.
                Dissolve(ent, true);
                _popup.PopupEntity(Loc.GetString("wg-protean-pet-thin"), protean, protean, PopupType.MediumCaution);
                return;
            }
        }

        if (ent.Comp.Following != anchor)
        {
            ent.Comp.Following = anchor;
            _npc.SetBlackboard(ent, NPCBlackboard.FollowTarget, new EntityCoordinates(anchor, Vector2.Zero));
        }
    }

    private void OnSplit(Entity<WGProteanPetsComponent> ent, ref WGProteanPetSplitActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = GetPet(ent.Owner, ent.Comp) != null ? Recall(ent) : TrySplit(ent) != null;
    }

    /// <summary>Splits off the pet beside the Protean, or the host it rides, carrying <see cref="WGProteanPetsComponent.PetMass"/>.</summary>
    public EntityUid? TrySplit(Entity<WGProteanPetsComponent> ent)
    {
        if (HasComp<WGProteanDormantComponent>(ent) || !TryComp(ent, out WGNanomassComponent? nanomass))
            return null;

        if (GetPet(ent.Owner, ent.Comp) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-pet-already"), ent, ent);
            return null;
        }

        if (_nanomass.GetMass(ent) - ent.Comp.PetMass < nanomass.ThinThreshold)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-not-enough"), ent, ent);
            return null;
        }

        _nanomass.SpendMass(ent.Owner, ent.Comp.PetMass);
        var anchor = Anchor(ent);
        var uid = SpawnAttachedTo(ent.Comp.PetPrototype, _transform.GetMoverCoordinates(anchor));
        var pet = EnsureComp<WGProteanPetComponent>(uid);
        pet.Protean = ent;
        pet.Mass = ent.Comp.PetMass;
        pet.Slurry = nanomass.SlurryPrototype;
        pet.Following = anchor;
        pet.NextUpkeep = _timing.CurTime + ent.Comp.UpkeepInterval;
        Dirty(uid, pet);
        _look.Paint(uid, ent);
        ent.Comp.Pet = uid;
        ShowActions(ent);

        _actions.AddAction(uid, ref pet.ReturnActionEntity, ent.Comp.ReturnAction);
        _actions.AddAction(uid, ref pet.SpeechActionEntity, ent.Comp.SpeechAction);
        // The pet knows the Protean's languages, for when it speaks plainly.
        var spoken = _language.GetSpokenLanguages(ent);
        foreach (var language in _language.GetUnderstoodLanguages(ent))
        {
            _language.AddLanguage(uid, language, addSpoken: spoken.Contains(language));
        }

        _npc.SetBlackboard(uid, NPCBlackboard.FollowTarget, new EntityCoordinates(anchor, Vector2.Zero));
        _popup.PopupEntity(Loc.GetString("wg-protean-pet-split-others", ("name", Identity.Entity(anchor, EntityManager))),
            uid, Filter.PvsExcept(ent), true);
        _popup.PopupEntity(Loc.GetString("wg-protean-pet-split-self"), ent, ent);
        _sounds.Play(uid, WGProteanSound.PetSplit);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} split off a sludge pet {ToPrettyString(uid):pet} for {ent.Comp.PetMass:F1} mass");
        return uid;
    }

    /// <summary>Calls the pet back: it rolls up and rejoins, or dissolves where it is after <see cref="WGProteanPetsComponent.RecallDelay"/>.</summary>
    public bool Recall(Entity<WGProteanPetsComponent> ent)
    {
        if (GetPet(ent.Owner, ent.Comp) is not { } uid || !TryComp(uid, out WGProteanPetComponent? pet))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-pet-none"), ent, ent);
            return false;
        }

        if (pet.RecallAt != null)
            return false;

        pet.RecallAt = _timing.CurTime + ent.Comp.RecallDelay;
        _npc.SetBlackboard(uid, FollowCloseRange, RecallCloseRange);
        _npc.SetBlackboard(uid, FollowRange, RecallCloseRange);
        _popup.PopupEntity(Loc.GetString("wg-protean-pet-recall"), ent, ent);
        return true;
    }

    /// <summary>
    /// Ends the pet. With <paramref name="toProtean"/> its mass goes back into the Protean, as much as the seed holds;
    /// whatever is left spills as slurry where the pet was. A player in it goes back to the Protean first.
    /// </summary>
    public void Dissolve(Entity<WGProteanPetComponent> ent, bool toProtean)
    {
        if (TerminatingOrDeleted(ent))
            return;

        Unfocus(ent);
        var protean = ent.Comp.Protean;
        if (toProtean && ent.Comp.Mass > 0f && !TerminatingOrDeleted(protean) && _nanomass.GetSeed(protean) is { } seed)
        {
            var given = Math.Min(ent.Comp.Mass, seed.Comp.MaxCharge - seed.Comp.CurrentCharge);
            if (given > 0f)
            {
                _nanomass.SetMass(protean, seed.Comp.CurrentCharge + given);
                ent.Comp.Mass -= given;
            }
        }

        Forget(ent);
        DropAll(ent);
        _popup.PopupEntity(Loc.GetString("wg-protean-pet-dissolve"), ent, PopupType.Small);
        _sounds.Play(ent, WGProteanSound.PetEnd);
        QueueDel(ent);
    }

    /// <summary>The Protean no longer has this pet.</summary>
    private void Forget(Entity<WGProteanPetComponent> ent)
    {
        if (!TryComp(ent.Comp.Protean, out WGProteanPetsComponent? pets) || pets.Pet != ent.Owner)
            return;

        pets.Pet = null;
        ShowActions((ent.Comp.Protean, pets));
    }

    private void OnFocus(Entity<WGProteanPetsComponent> ent, ref WGProteanPetFocusActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryFocus(ent);
    }

    /// <summary>Moves the Protean's player into the pet, leaving the body where it is.</summary>
    public bool TryFocus(Entity<WGProteanPetsComponent> ent)
    {
        if (GetPet(ent.Owner, ent.Comp) is not { } pet)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-pet-none"), ent, ent);
            return false;
        }

        if (!HasComp<ActorComponent>(ent)
            || !_mind.TryGetMind(ent, out var mindId, out var mind)
            || mind.VisitingEntity != null
            || HasComp<VisitingMindComponent>(pet)
            || HasComp<ActorComponent>(pet))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-pet-focus-refuse"), ent, ent);
            return false;
        }

        _mind.Visit(mindId, pet, mind);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} moved their focus into their sludge pet {ToPrettyString(pet):pet}");
        return true;
    }

    private void OnReturn(Entity<WGProteanPetComponent> ent, ref WGProteanPetReturnActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = Unfocus(ent);
    }

    /// <summary>Sends a player focused on the pet back to the Protean; false if nobody was in it.</summary>
    public bool Unfocus(Entity<WGProteanPetComponent> ent)
    {
        if (!TryComp(ent, out VisitingMindComponent? visiting) || visiting.MindId is not { } mindId)
            return false;

        _mind.UnVisit(mindId);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Comp.Protean):player} moved their focus back from their sludge pet {ToPrettyString(ent.Owner):pet}");
        return true;
    }

    /// <summary>Leaves what the pet holds and wears where it is; none of it goes with the pet.</summary>
    private void DropAll(EntityUid pet)
    {
        var containers = _hands.EnumerateHands(pet).Select(hand => hand.Container).OfType<BaseContainer>().ToList();
        if (_inventory.TryGetContainerSlotEnumerator(pet, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                containers.Add(slot);
            }
        }

        foreach (var container in containers)
        {
            _container.EmptyContainer(container, force: true);
        }
    }

    private void OnSpeech(Entity<WGProteanPetComponent> ent, ref WGProteanPetSpeechActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SetPlain(ent, !ent.Comp.Plain);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Plain ? "wg-protean-pet-speech-plain" : "wg-protean-pet-speech-hum"), ent, ent);
    }

    /// <summary>Has the pet speak plainly, or hum whatever it tries to say.</summary>
    public void SetPlain(Entity<WGProteanPetComponent> ent, bool plain)
    {
        ent.Comp.Plain = plain;
        if (plain)
            RemComp<ReplacementAccentComponent>(ent);
        else
            EnsureComp<ReplacementAccentComponent>(ent).Accent = ent.Comp.Hum;

        _actions.SetToggled(ent.Comp.SpeechActionEntity, plain);
    }

    /// <summary>The Protean's player is in the pet, so the body they left is awake with its attention here.</summary>
    private void OnPetAttached(Entity<WGProteanPetComponent> ent, ref PlayerAttachedEvent args)
    {
        if (!TerminatingOrDeleted(ent.Comp.Protean) && _mind.TryGetMind(args.Player, out _, out var mind)
            && mind.OwnedEntity == ent.Comp.Protean)
            EnsureComp<WGProteanAwayComponent>(ent.Comp.Protean);

        _nanomass.ShowGauge(ent.Comp.Protean);
        _worn.ShowPetLine(ent.Comp.Protean);
    }

    /// <summary>Back in the body, or disconnected, in which case the body shows as SSD like any other.</summary>
    private void OnPetDetached(Entity<WGProteanPetComponent> ent, ref PlayerDetachedEvent args)
    {
        RemComp<WGProteanAwayComponent>(ent.Comp.Protean);
        _nanomass.ClearGauge(ent.Comp.Protean, ent);
        _worn.ShowPetLine(ent.Comp.Protean);
    }

    /// <summary>A collapsing Protean has no room for the pet: the player comes home first, and the pet spills.</summary>
    private void OnCollapsing(Entity<WGProteanPetsComponent> ent, ref WGProteanCollapsingEvent args)
    {
        if (GetPet(ent.Owner, ent.Comp) is { } pet && TryComp(pet, out WGProteanPetComponent? comp))
            Dissolve((pet, comp), false);
    }

    private void OnProteanTerminating(Entity<WGProteanPetsComponent> ent, ref EntityTerminatingEvent args)
    {
        if (GetPet(ent.Owner, ent.Comp) is { } pet && TryComp(pet, out WGProteanPetComponent? comp))
            Dissolve((pet, comp), false);
    }

    /// <summary>A pet destroyed, or dissolved with mass it couldn't give back, spills that mass as slurry.</summary>
    private void OnPetTerminating(Entity<WGProteanPetComponent> ent, ref EntityTerminatingEvent args)
    {
        Unfocus(ent);
        Forget(ent);

        var coords = _transform.GetMoverCoordinates(ent);
        if (TerminatingOrDeleted(coords.EntityId))
            return;

        DropAll(ent);
        if (ent.Comp.Mass <= 0f)
            return;

        _nanomass.SpillSlurry(coords, ent.Comp.Slurry, ent.Comp.Mass);
        ent.Comp.Mass = 0f;
    }
}
