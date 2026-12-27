using System.Linq;
using Content.Server._WG.Encounters.Systems;
using Content.Server.Construction.Components;
using Content.Server.Destructible;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Vehicles.Crushing;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Eating the furniture: the menu in <see cref="WGProteanAppetitePrototype"/>, a bite at a time, by what each thing is made
/// of. Nothing off the menu, in use, holding something, powered, locked, or part of a station or a shop. On somebody
/// else's ship everyone aboard hears it. The Eat action does this and absorbs loose material too, which a worn Protean
/// has no other way to reach.
/// </summary>
public sealed partial class WGProteanChewSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWorkSystem _work = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    /// <summary>A ship's crew is told of the same meal at most this often.</summary>
    private static readonly TimeSpan AlarmInterval = TimeSpan.FromSeconds(30);

    /// <summary>A body this close to full takes no further bite by itself.</summary>
    private const float FullMargin = 1f;

    /// <summary>What each entity prototype is on each menu, worked out once.</summary>
    private readonly Dictionary<(string Menu, string Proto), WGProteanDish?> _dishes = new();

    /// <summary>When each ship's crew may next be told.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _alarmed = new();

    private readonly HashSet<Entity<TraderShopComponent>> _shops = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<WGProteanWorkComponent, GetVerbsEvent<InnateVerb>>(OnVerbs);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanEatActionEvent>(OnEat);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanEatActionEvent>(OnDriverEat);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanChewDoAfterEvent>(OnBite);
        SubscribeLocalEvent<WGProteanBittenComponent, ExaminedEvent>(OnBittenExamined);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _dishes.Clear();
    }

    /// <summary>What a piece of furniture is on the Protean's menu, or null when it isn't on it.</summary>
    public WGProteanDish? DishOf(Entity<WGProteanWorkComponent> ent, EntityUid thing)
    {
        if (MetaData(thing).EntityPrototype is not { } proto
            || !_proto.TryIndex(ent.Comp.Appetite, out var appetite)
            || !HasComp<DamageableComponent>(thing)
            || !HasComp<DestructibleComponent>(thing)
            || _whitelist.IsWhitelistPass(appetite.NeverWith, thing))
            return null;

        return DishOf(appetite, proto);
    }

    /// <summary>What an entity prototype is on a menu, by its family and what it is built like.</summary>
    public WGProteanDish? DishOf(WGProteanAppetitePrototype appetite, EntityPrototype proto)
    {
        var key = (appetite.ID, proto.ID);
        if (_dishes.TryGetValue(key, out var known))
            return known;

        var family = Family(proto.ID);
        WGProteanDish? dish = null;
        if (!appetite.Never.Any(never => family.Contains(never.Id)) && !Has(proto, appetite.NeverWith))
            dish = appetite.Dishes.FirstOrDefault(d => Matches(d, proto, family));

        _dishes[key] = dish;
        return dish;
    }

    private bool Matches(WGProteanDish dish, EntityPrototype proto, HashSet<string> family)
    {
        if (!dish.Families.Any(id => family.Contains(id.Id)) || dish.With != null && !Has(proto, dish.With))
            return false;

        return dish.DamageSets.Count == 0
               || proto.TryComp(out DamageableComponent? damageable, Factory)
               && damageable.DamageModifierSetId is { } set
               && dish.DamageSets.Contains(set);
    }

    /// <summary>A prototype's ID and those of everything it inherits from, abstract ones included.</summary>
    public HashSet<string> Family(string proto)
    {
        return _proto.EnumerateAllParents<EntityPrototype>(proto, includeSelf: true).Select(parent => parent.id).ToHashSet();
    }

    /// <summary>Whether a prototype has any of the list's components or tags.</summary>
    private bool Has(EntityPrototype proto, EntityWhitelist? list)
    {
        if (list?.Components?.Any(name => proto.Components.ContainsKey(name)) == true)
            return true;

        return list?.Tags is { } tags && VehicleSmashRuleSystem.TryGetTags(proto, out var carried) && tags.Any(carried.Contains);
    }

    /// <summary>Mass left in a piece of furniture, or null when it isn't on the menu.</summary>
    public float? MassLeft(Entity<WGProteanWorkComponent> ent, EntityUid thing)
    {
        if (DishOf(ent, thing) is not { } dish || !TryComp(ent, out WGNanomassComponent? nanomass))
            return null;

        return CompOrNull<WGProteanBittenComponent>(thing)?.Left ?? _nanomass.MassOf((ent, nanomass), dish.Materials);
    }

    /// <summary>Why it can't eat this now, or null when it can. What isn't on the menu has no line of its own.</summary>
    public LocId? Refusal(Entity<WGProteanWorkComponent> ent, EntityUid thing)
    {
        if (DishOf(ent, thing) == null)
            return "wg-protean-eat-refuse";

        if (TryComp(thing, out StrapComponent? strap) && strap.BuckledEntities.Count > 0)
            return "wg-protean-eat-refuse-used";

        // Solutions sit in containers too; only held things count, a machine frame's board and parts among them.
        if (TryComp(thing, out ContainerManagerComponent? containers)
            && containers.Containers.Values.Any(c => c.ContainedEntities.Any(e => !HasComp<SolutionComponent>(e))))
            return "wg-protean-absorb-refuse-container";

        if (TryComp(thing, out LockComponent? held) && held.Locked)
            return "wg-protean-eat-refuse-locked";

        if (Transform(thing).GridUid is { } grid && _ships.IsStation(grid))
            return "wg-protean-eat-refuse-station";

        _shops.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(thing), ent.Comp.ShopRange, _shops);
        return _shops.Count > 0 ? "wg-protean-eat-refuse-station" : null;
    }

    private void OnVerbs(Entity<WGProteanWorkComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || DishOf(ent, args.Target) == null)
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-eat-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () =>
            {
                if (_work.TryBody(ent, out var body))
                    StartEat(ent, body, target);
            },
        });
    }

    private void OnDriverEat(Entity<WGProteanControlledComponent> ent, ref WGProteanEatActionEvent args)
    {
        if (_work.Driver(ent) is { } protean)
            OnEat(protean, ref args);
    }

    private void OnEat(Entity<WGProteanWorkComponent> ent, ref WGProteanEatActionEvent args)
    {
        if (args.Handled || !_work.TryBody(ent, out var body))
            return;

        args.Handled = StartEat(ent, body, args.Target);
    }

    /// <summary>
    /// Starts on something within reach of the body: a bite of furniture, or loose material as the Absorb verb takes it.
    /// Refusals are told at once.
    /// </summary>
    public bool StartEat(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityUid thing)
    {
        if (!_interaction.InRangeAndAccessible(body, thing, ent.Comp.Reach))
        {
            _seats.Tell(ent, Loc.GetString("wg-protean-work-far"));
            return false;
        }

        if (!TryComp(ent, out WGNanomassComponent? nanomass))
            return false;

        if (DishOf(ent, thing) == null && _nanomass.Absorbable((ent, nanomass), thing))
            return _nanomass.StartAbsorb((ent, nanomass), thing, null);

        if (!CanEat(ent, thing))
            return false;

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, ent.Comp.ChewTime,
            new WGProteanChewDoAfterEvent(), ent, target: thing)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = body == ent.Owner,
            DistanceThreshold = ent.Comp.Reach,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
        if (!started)
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-eat-start",
                ("name", Identity.Entity(body, EntityManager)), ("thing", Identity.Entity(thing, EntityManager))),
            body, Filter.PvsExcept(ent), true);
        return true;
    }

    private bool CanEat(Entity<WGProteanWorkComponent> ent, EntityUid thing)
    {
        var refusal = Refusal(ent, thing);
        if (refusal == null && _nanomass.Room(ent) <= 0.01f)
            refusal = "wg-protean-absorb-full";

        if (refusal is not { } line)
            return true;

        _seats.Tell(ent, Loc.GetString(line));
        return false;
    }

    private void OnBite(Entity<WGProteanWorkComponent> ent, ref WGProteanChewDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } thing || _work.Body(ent) != args.User)
            return;

        args.Handled = true;
        args.Repeat = TryBite(ent, args.User, thing, args.Bites == 0)
                      && !TerminatingOrDeleted(thing)
                      && !EntityManager.IsQueuedForDeletion(thing)
                      && _nanomass.Room(ent) > FullMargin;
        args.Bites++;
    }

    /// <summary>
    /// Takes one bite now. A bitten thing can't be taken apart for its whole materials any more. The first bite of a meal
    /// says so, and so does the last.
    /// </summary>
    public bool TryBite(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityUid thing, bool first)
    {
        if (!TryComp(ent, out WGNanomassComponent? nanomass) || !CanEat(ent, thing) || DishOf(ent, thing) is not { } dish)
            return false;

        if (!TryComp(thing, out WGProteanBittenComponent? bitten))
        {
            bitten = AddComp<WGProteanBittenComponent>(thing);
            bitten.Whole = bitten.Left = _nanomass.MassOf((ent, nanomass), dish.Materials);
            RemComp<ConstructionComponent>(thing);
        }

        var mass = MathF.Min(MathF.Min(ent.Comp.ChewBite, bitten.Left), _nanomass.Room(ent));
        bitten.Left -= mass;
        var gone = bitten.Left <= 0.01f;
        var name = Identity.Entity(thing, EntityManager);
        var line = gone ? Loc.GetString("wg-protean-eat-gone", ("thing", name))
            : first ? Loc.GetString("wg-protean-eat-self", ("thing", name))
            : null;
        if (_nanomass.Taste(ent, dish.Materials.Keys.Select(material => material.Id)) is { } taste)
            line = line == null ? taste : line + "\n" + taste;

        _nanomass.TakeIn((ent, nanomass), mass, dish.Materials.Keys);
        _sounds.Play(thing, WGProteanSound.Chew);
        var grid = Transform(thing).GridUid;
        if (first || gone)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
                $"{ToPrettyString(ent.Owner):player} {(gone ? "finished eating" : "began eating")} {ToPrettyString(thing):thing} on {ToPrettyString(grid ?? EntityUid.Invalid):grid} from {ToPrettyString(body):host}");
        }

        if (first && grid is { } ship && Alarm(ship, ent, body))
            line = (line == null ? "" : line + "\n") + Loc.GetString("wg-protean-eat-heard");

        if (line != null)
            _seats.Tell(ent, line);

        if (gone)
            QueueDel(thing);
        return true;
    }

    /// <summary>Everyone aboard hears a ship being eaten by someone who isn't its crew. True when they do.</summary>
    private bool Alarm(EntityUid grid, EntityUid protean, EntityUid body)
    {
        if (!IsOwned(grid) || IsCrew(protean, grid) || IsCrew(body, grid))
            return false;

        var now = _timing.CurTime;
        if (_alarmed.TryGetValue(grid, out var next) && now < next)
            return true;

        foreach (var (old, until) in _alarmed.ToArray())
        {
            if (until <= now)
                _alarmed.Remove(old);
        }

        _alarmed[grid] = now + AlarmInterval;
        var aboard = Filter.BroadcastGrid(grid);
        _sounds.PlayTo(aboard, WGProteanSound.Chew);
        foreach (var session in aboard.Recipients)
        {
            if (session.AttachedEntity is { } listener && listener != protean && listener != _seats.Seat(protean))
                _popup.PopupEntity(Loc.GetString("wg-protean-eat-aboard"), listener, listener, PopupType.LargeCaution);
        }

        return true;
    }

    /// <summary>Whether a ship belongs to someone.</summary>
    public bool IsOwned(EntityUid grid)
    {
        return HasComp<ShuttleDeedComponent>(grid)
               || TryComp(grid, out WGShipAccessComponent? access)
               && (access.OwnerKeys.Count > 0 || access.OwnerUsers.Count > 0 || access.BuyerKey != null);
    }

    /// <summary>Whether someone is a ship's crew: its owner, a manager, a card its owner has let in, or one of its faction.</summary>
    public bool IsCrew(EntityUid person, EntityUid grid)
    {
        if (_access.CanManage(person, grid))
            return true;

        if (!TryComp(grid, out WGShipAccessComponent? access))
            return false;

        if (access.Mode == WGShipAccessMode.Faction && _access.IsFactionGrid(grid, out _)
            && CompOrNull<CompanyComponent>(person)?.CompanyName == CompOrNull<CompanyComponent>(grid)?.CompanyName)
            return true;

        return _access.TryGetCard(person, out var card) && _access.TryGetKey(card, out var key)
               && (access.CrewKeys.Contains(key) || access.CompanyKeys.Contains(key) || _access.TryGetEntry(access, key, out _));
    }

    private void OnBittenExamined(Entity<WGProteanBittenComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.Whole <= 0f ? 0f : ent.Comp.Left / ent.Comp.Whole;
        args.PushMarkup(Loc.GetString(left > 0.66f ? "wg-protean-bitten-little"
            : left > 0.33f ? "wg-protean-bitten-half"
            : "wg-protean-bitten-most"));
    }
}
