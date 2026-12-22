using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Temperature.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The bonded Protean: a stapled Protean in a harness (<see cref="WGProteanBondedHarnessComponent"/>) that works as a
/// plain modsuit for whoever wears it. It eats, runs thin and collapses like any Protean, is fed only by its wearer,
/// and never acts. A player Protean can pull the staple from a collapsed one nobody wears, which makes it a ghost role
/// and ends the purchase (<see cref="WGProteanBondedFreedEvent"/>). Its sounds and barks are in the Voice partial,
/// reaching for it in the Reach one and loosening the staple in the Loosen one.
/// </summary>
public sealed partial class WGProteanBondedSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanCollapseSystem _collapse = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    /// <summary>Mass at or below which a bonded Protean has starved and collapses.</summary>
    private const float StarvedMass = 0.01f;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanBondedHarnessComponent, MapInitEvent>(OnHarnessMapInit);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, WGProteanBondedFreeDoAfterEvent>(OnFreeDoAfter);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, WGProteanBondedReachDoAfterEvent>(OnReachDoAfter);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, WGProteanBondedLoosenDoAfterEvent>(OnLoosenDoAfter);
        SubscribeLocalEvent<WGProteanBondedHarnessComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnWearerHurt);
        SubscribeLocalEvent<WGProteanComponent, GetVerbsEvent<InnateVerb>>(OnProteanVerbs);
        SubscribeLocalEvent<WGProteanBondedComponent, MapInitEvent>(OnBondedMapInit);
        SubscribeLocalEvent<WGProteanBondedComponent, WGProteanSlackEvent>(OnSlack);
        SubscribeLocalEvent<WGProteanBondedComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<WGProteanBondedComponent, WGProteanCollapsingEvent>(OnCollapsing);
        SubscribeLocalEvent<WGProteanBondedComponent, WGProteanFedEvent>(OnFed);
    }

    /// <summary>Spawns the bonded Protean into the harness's rider slot.</summary>
    private void OnHarnessMapInit(Entity<WGProteanBondedHarnessComponent> ent, ref MapInitEvent args)
    {
        var rider = _container.EnsureContainer<ContainerSlot>(ent, WGProteanWornComponent.RiderContainer);
        if (rider.ContainedEntity != null)
            return;

        var mob = SpawnInContainerOrDrop(ent.Comp.Bonded, ent, WGProteanWornComponent.RiderContainer);
        var bonded = EnsureComp<WGProteanBondedComponent>(mob);
        bonded.Harness = ent;
        Dirty(mob, bonded);

        var harness = EnsureComp<WGProteanHarnessComponent>(ent);
        harness.Protean = mob;
        Dirty(ent, harness);
    }

    /// <summary>A serial for a name, until it is known whose it is, and every consent toggle off: it has no mind to give one.</summary>
    private void OnBondedMapInit(Entity<WGProteanBondedComponent> ent, ref MapInitEvent args)
    {
        SetSerial(ent, _random.Next(1000, 10000));

        var consent = EnsureComp<ConsentComponent>(ent);
        foreach (var toggle in _proto.EnumeratePrototypes<ConsentTogglePrototype>())
        {
            consent.ConsentSettings.Toggles[toggle.ID] = "off";
        }

        Dirty(ent, consent);

        // Sealed in the harness: a contained mob otherwise feels the air of the tile under it, and vacuum would wear it down.
        EnsureComp<PressureImmunityComponent>(ent);
        EnsureComp<TemperatureImmunityComponent>(ent);
        ScheduleIdle(ent);
    }

    private void SetSerial(Entity<WGProteanBondedComponent> ent, int serial)
    {
        _meta.SetEntityName(ent, Loc.GetString(ent.Comp.SerialName, ("serial", serial.ToString())));
    }

    /// <summary>Gives the bonded Protean in a harness the serial its buyer knows it by.</summary>
    public void SetSerial(EntityUid harness, int serial)
    {
        if (CompOrNull<WGProteanHarnessComponent>(harness)?.Protean is { } mob && TryComp(mob, out WGProteanBondedComponent? bonded))
            SetSerial((mob, bonded), serial);
    }

    /// <summary>The wearer becomes the harness's host, which lets them feed it through the harness.</summary>
    private void OnEquipped(Entity<WGProteanBondedHarnessComponent> ent, ref GotEquippedEvent args)
    {
        if (_doAfter.IsRunning(ent.Comp.Loosening))
            _doAfter.Cancel(ent.Comp.Loosening);

        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Protean is not { } mob || mob == args.Equipee)
            return;

        harness.Host = args.Equipee;
        Dirty(ent, harness);
        if (TryComp(mob, out WGProteanBondedComponent? bonded))
        {
            ScheduleIdle((mob, bonded));
            React((mob, bonded), WGProteanBondedReaction.Worn);
        }
    }

    private void OnUnequipped(Entity<WGProteanBondedHarnessComponent> ent, ref GotUnequippedEvent args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Host != args.Equipee)
            return;

        harness.Host = null;
        Dirty(ent, harness);
        if (TryComp(harness.Protean, out WGProteanBondedComponent? bonded))
        {
            bonded.InVacuum = false;
            React((harness.Protean.Value, bonded), WGProteanBondedReaction.TakenOff);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;

        // Collapsing raises events on the mob; nothing here is added or removed on the harness.
        var harnesses = new List<(Entity<WGProteanBondedHarnessComponent> Bonded, WGProteanHarnessComponent Harness, ModSuitComponent Suit)>();
        var query = EntityQueryEnumerator<WGProteanBondedHarnessComponent, WGProteanHarnessComponent, ModSuitComponent>();
        while (query.MoveNext(out var uid, out var bondedHarness, out var harness, out var suit))
        {
            harnesses.Add(((uid, bondedHarness), harness, suit));
        }

        foreach (var (bondedHarness, harness, suit) in harnesses)
        {
            if (harness.Protean is not { } mob
                || TerminatingOrDeleted(mob)
                || !TryComp(mob, out WGProteanBondedComponent? bonded)
                || !TryComp(mob, out WGNanomassComponent? nanomass))
                continue;

            UpdateBonded(bondedHarness, (bondedHarness.Owner, suit), (mob, bonded, nanomass), now);
        }
    }

    /// <summary>Upkeep by whether the plates are out, starvation, and what it notices about its wearer.</summary>
    private void UpdateBonded(Entity<WGProteanBondedHarnessComponent> bondedHarness, Entity<ModSuitComponent> suit,
        Entity<WGProteanBondedComponent, WGNanomassComponent> mob, TimeSpan now)
    {
        // Whoever was loosening the staple may have gone without a word.
        if (bondedHarness.Comp.Loosening != null && !_doAfter.IsRunning(bondedHarness.Comp.Loosening))
            StopLoosening(bondedHarness);

        // Collapsed: the suit stays off and the plates in until it is fed back up.
        var bonded = mob.Comp1;
        if (HasComp<WGProteanDormantComponent>(mob))
        {
            bonded.Collapsed = true;
            bonded.ThinSince = null;
            if (suit.Comp.State != ModSuitState.Inactive)
                _modSuit.ForceDeactivate(suit, false);
            _modSuit.RetractAll(suit);
            return;
        }

        if (bonded.Collapsed)
        {
            bonded.Collapsed = false;
            React((mob.Owner, bonded), WGProteanBondedReaction.Reform, force: true);
        }

        if (!mob.Comp2.Thin)
            bonded.ThinSince = null;
        else
            bonded.ThinSince ??= now;

        var mass = _nanomass.GetMass(mob);
        if (mass <= StarvedMass)
        {
            Starve(bondedHarness, (mob.Owner, bonded), suit.Comp.Wearer, now);
            return;
        }

        // Full upkeep with the plates out, a sixteenth with them stowed.
        var stowed = !_modSuit.GetDeployedParts(suit).Any();
        if (mob.Comp2.Pooled != stowed)
        {
            mob.Comp2.Pooled = stowed;
            Dirty(mob.Owner, mob.Comp2);
        }

        var wearer = suit.Comp.Wearer;
        var hungry = mass < bonded.HungryMass;
        if (hungry && !bonded.Hungry)
        {
            if (wearer is { } told)
                _popup.PopupEntity(Loc.GetString("wg-protean-bonded-hungry"), told, told, PopupType.Medium);
            React((mob.Owner, bonded), WGProteanBondedReaction.Hungry);
        }

        if (bonded.Hungry != hungry)
        {
            bonded.Hungry = hungry;
            Dirty(mob.Owner, bonded);
        }

        if (mob.Comp2.Thin && !bonded.Thin)
            React((mob.Owner, bonded), WGProteanBondedReaction.Thin);
        bonded.Thin = mob.Comp2.Thin;

        if (wearer is not { } who)
            return;

        if (now >= bonded.NextEnvironment)
        {
            bonded.NextEnvironment = now + bonded.EnvironmentInterval;
            var pressure = _atmos.GetContainingMixture(who, excite: false)?.Pressure ?? 0f;
            var vacuum = pressure < bonded.VacuumPressure;
            if (vacuum && !bonded.InVacuum)
                React((mob.Owner, bonded), WGProteanBondedReaction.Vacuum);
            bonded.InVacuum = vacuum;
        }

        if (now >= bonded.NextIdle)
        {
            ScheduleIdle((mob.Owner, bonded));
            React((mob.Owner, bonded), WGProteanBondedReaction.Idle);
        }
    }

    /// <summary>
    /// Collapses a bonded Protean that ran out of mass. It counts as neglect if it had been thin for
    /// <see cref="WGProteanBondedHarnessComponent.NeglectTime"/>, unless whoever wears it, or wore it last, isn't its owner,
    /// so neither an EMP, a beating nor a thief counts.
    /// </summary>
    private void Starve(Entity<WGProteanBondedHarnessComponent> bondedHarness, Entity<WGProteanBondedComponent> mob, EntityUid? wearer, TimeSpan now)
    {
        var thin = now - (mob.Comp.ThinSince ?? now);
        if (!_collapse.TryCollapse(mob))
            return;

        var attempt = new WGProteanBondedNeglectAttemptEvent(wearer, thin < bondedHarness.Comp.NeglectTime);
        RaiseLocalEvent(bondedHarness, ref attempt);
        if (attempt.Cancelled)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.Low,
                $"bonded Protean {ToPrettyString(mob.Owner):protean} in {ToPrettyString(bondedHarness.Owner):harness} ran out of mass, {thin.TotalSeconds:F0} s after running thin, worn by {ToPrettyString(wearer):wearer}; not counted as neglect");
            return;
        }

        bondedHarness.Comp.NeglectCollapses++;
        Dirty(bondedHarness);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium,
            $"bonded Protean {ToPrettyString(mob.Owner):protean} in {ToPrettyString(bondedHarness.Owner):harness} starved; neglect collapses now {bondedHarness.Comp.NeglectCollapses}");

        var ev = new WGProteanBondedNeglectedEvent(mob, bondedHarness.Comp.NeglectCollapses);
        RaiseLocalEvent(bondedHarness, ref ev);
    }

    /// <summary>Running thin or an EMP: the suit goes off, and thin drops the plates.</summary>
    private void OnSlack(Entity<WGProteanBondedComponent> ent, ref WGProteanSlackEvent args)
    {
        if (_harness.GetHarness(ent) is not { } harness)
            return;

        Entity<ModSuitComponent> suit = (harness.Owner, harness.Comp2);
        if (suit.Comp.State != ModSuitState.Inactive)
            _modSuit.ForceDeactivate(suit, false);

        if (args.DropPlates && _modSuit.RetractAll(suit) && suit.Comp.Wearer is { } wearer)
            _popup.PopupEntity(Loc.GetString("wg-protean-bonded-plates-drop"), wearer, wearer, PopupType.MediumCaution);
    }

    /// <summary>Its own notice goes to nobody, so the wearer hears about a pulse at their cursor, clear of the plates' one.</summary>
    private void OnEmp(Entity<WGProteanBondedComponent> ent, ref EmpPulseEvent args)
    {
        if (!HasComp<WGProteanDormantComponent>(ent) && CompOrNull<ModSuitComponent>(ent.Comp.Harness)?.Wearer is { } wearer)
            _popup.PopupCursor(Loc.GetString("wg-protean-bonded-emp"), wearer, PopupType.MediumCaution);
    }

    private void OnCollapsing(Entity<WGProteanBondedComponent> ent, ref WGProteanCollapsingEvent args)
    {
        React(ent, WGProteanBondedReaction.Collapse, force: true);
    }

    private void OnFed(Entity<WGProteanBondedComponent> ent, ref WGProteanFedEvent args)
    {
        React(ent, WGProteanBondedReaction.Fed);
    }

    /// <summary>It notices its wearer being hurt, whether or not the plates stop it.</summary>
    private void OnWearerHurt(Entity<WGProteanBondedHarnessComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness)
            || !TryComp(harness.Protean, out WGProteanBondedComponent? bonded)
            || HasComp<WGProteanDormantComponent>(harness.Protean))
            return;

        var harm = args.Args.OriginalDamage.DamageDict.Values.Where(v => v > FixedPoint2.Zero).Sum(v => v.Float());
        if (harm >= bonded.HurtThreshold)
            React((harness.Protean.Value, bonded), WGProteanBondedReaction.WearerHurt);
    }

    /// <summary>How full it is, that it is stapled, and to another Protean, that it is awake in there.</summary>
    private void OnExamined(Entity<WGProteanBondedHarnessComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp(ent, out WGProteanHarnessComponent? harness) || harness.Protean is not { } mob || TerminatingOrDeleted(mob))
            return;

        args.PushMarkup(Loc.GetString("wg-protean-bonded-examine-staple"));
        var mass = _nanomass.GetMass(mob);
        var seed = _nanomass.GetSeed(mob);
        var collapsed = HasComp<WGProteanDormantComponent>(mob);
        if (collapsed)
        {
            var reform = CompOrNull<WGProteanSeedComponent>(seed?.Owner)?.ReformMass ?? 40f;
            var percent = (int) Math.Clamp(mass / reform * 100f, 0f, 100f);
            args.PushMarkup(Loc.GetString("wg-protean-bonded-examine-collapsed", ("percent", percent)));
        }
        else
        {
            var max = Math.Max(seed?.Comp.MaxCharge ?? 100f, 1f);
            var percent = (int) Math.Clamp(mass / max * 100f, 0f, 100f);
            var thin = TryComp(mob, out WGNanomassComponent? nanomass) && nanomass.Thin;
            args.PushMarkup(Loc.GetString(thin ? "wg-protean-bonded-examine-thin" : "wg-protean-bonded-examine-mass", ("percent", percent)));
        }

        if (ent.Comp.Loosening != null)
            args.PushMarkup(Loc.GetString("wg-protean-bonded-examine-loosening"));

        if (HasComp<WGProteanWearableComponent>(args.Examiner))
            args.PushMarkup(Loc.GetString(CanFree(ent, out _) ? "wg-protean-bonded-examine-protean-free" : "wg-protean-bonded-examine-protean"));
    }

    /// <summary>
    /// Reaching for the bonded Protean, its wearer's hush, and a player Protean's way to loosen the staple of one nobody
    /// wears and pull it once it has collapsed.
    /// </summary>
    private void OnVerbs(Entity<WGProteanBondedHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        AddReachVerb(ent, ref args);
        AddHushVerb(ent, ref args);
        if (!HasComp<WGProteanWearableComponent>(args.User) || HasComp<WGProteanDormantComponent>(args.User))
            return;

        AddLoosenVerb(ent, ref args);
        if (!CanFree(ent, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-protean-bonded-free-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
            Act = () => StartFree(ent, user),
        });
    }

    /// <summary>Whether the staple can come out: the bonded Protean has collapsed and nobody wears the harness.</summary>
    public bool CanFree(Entity<WGProteanBondedHarnessComponent> ent, out EntityUid mob)
    {
        mob = default;
        if (!TryComp(ent, out WGProteanHarnessComponent? harness)
            || harness.Protean is not { } bonded
            || TerminatingOrDeleted(bonded)
            || !HasComp<WGProteanBondedComponent>(bonded)
            || !HasComp<WGProteanDormantComponent>(bonded)
            || CompOrNull<ModSuitComponent>(ent)?.Wearer != null)
            return false;

        mob = bonded;
        return true;
    }

    /// <summary>Starts pulling the staple, over <see cref="WGProteanBondedHarnessComponent.FreeTime"/>.</summary>
    public bool StartFree(Entity<WGProteanBondedHarnessComponent> ent, EntityUid user)
    {
        if (!CanFree(ent, out _))
            return false;

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.FreeTime, new WGProteanBondedFreeDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-free-start", ("user", Identity.Entity(user, EntityManager))), ent, PopupType.Medium);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(user):player} started freeing the bonded Protean in {ToPrettyString(ent.Owner):harness}");
        return true;
    }

    private void OnFreeDoAfter(Entity<WGProteanBondedHarnessComponent> ent, ref WGProteanBondedFreeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryFree(ent, args.User);
    }

    /// <summary>
    /// Pulls the staple: the bonded Protean becomes an ordinary collapsed Protean in its seed, with the player layer and a
    /// ghost role, wearing the harness as its own. Raises <see cref="WGProteanBondedFreedEvent"/> on the harness.
    /// </summary>
    public bool TryFree(Entity<WGProteanBondedHarnessComponent> ent, EntityUid freer)
    {
        if (!CanFree(ent, out var mob)
            || !TryComp(mob, out WGProteanDormantComponent? dormant)
            || !TryComp(ent, out WGProteanHarnessComponent? harness))
            return false;

        var layer = ent.Comp.FreedLayer;
        var roleName = Loc.GetString(ent.Comp.GhostRoleName);
        var roleDescription = Loc.GetString(ent.Comp.GhostRoleDescription);
        var roleRules = Loc.GetString(ent.Comp.GhostRoleRules);

        RemComp<WGProteanBondedComponent>(mob);
        RemComp<PressureImmunityComponent>(mob);
        RemComp<TemperatureImmunityComponent>(mob);
        StopLoosening(ent);
        RemComp<WGProteanBondedHarnessComponent>(ent);
        harness.Host = null;
        harness.MassPerJoule = new WGProteanHarnessComponent().MassPerJoule;
        Dirty(ent, harness);
        _meta.SetEntityName(ent, Loc.GetString("wg-protean-rig-name"));
        _meta.SetEntityDescription(ent, Loc.GetString("wg-protean-rig-desc"));

        if (TryComp(mob, out WGProteanComponent? look))
        {
            look.Accent = WGProteanComponent.DefaultAccent;
            Dirty(mob, look);
        }

        if (TryComp(mob, out WGNanomassComponent? nanomass) && nanomass.Pooled)
        {
            nanomass.Pooled = false;
            Dirty(mob, nanomass);
        }

        _collapse.ReleaseBonded((mob, dormant), ent);
        if (_proto.TryIndex(layer, out var proto))
            EntityManager.AddComponents(mob, proto, removeExisting: false);

        var role = EnsureComp<GhostRoleComponent>(mob);
        EnsureComp<GhostTakeoverAvailableComponent>(mob);
        role.RoleName = roleName;
        role.RoleDescription = roleDescription;
        role.RoleRules = roleRules;

        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-free-self"), freer, freer, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-protean-bonded-free-others", ("user", Identity.Entity(freer, EntityManager))),
            freer, Filter.PvsExcept(freer), true);
        _adminLog.Add(LogType.WGProtean, LogImpact.High,
            $"{ToPrettyString(freer):player} freed bonded Protean {ToPrettyString(mob):protean} from {ToPrettyString(ent.Owner):harness}; it is a ghost role and the harness is its own");

        var ev = new WGProteanBondedFreedEvent(ent, mob, freer);
        RaiseLocalEvent(ent, ref ev, broadcast: true);
        return true;
    }

    /// <summary>
    /// Sets the plate pattern of a bonded harness, for loadouts and its buyer's swaps. The suit must be off with its
    /// plates in. Modules that don't fit the new plates are added to <paramref name="dropped"/>.
    /// </summary>
    public bool TrySetPattern(EntityUid harness, ProtoId<ModPatternPrototype> pattern, List<EntityUid>? dropped = null)
    {
        return HasComp<WGProteanBondedHarnessComponent>(harness)
               && TryComp(harness, out ModSuitComponent? suit)
               && _modSuit.TryReplate((harness, suit), pattern, out _, dropped);
    }

    /// <summary>Whether a harness's bonded Protean is fed: neither thin nor collapsed.</summary>
    public bool IsFed(EntityUid harness)
    {
        return TryComp(harness, out WGProteanHarnessComponent? comp)
               && comp.Protean is { } mob
               && !HasComp<WGProteanDormantComponent>(mob)
               && TryComp(mob, out WGNanomassComponent? nanomass)
               && !nanomass.Thin
               && _nanomass.GetMass(mob) > StarvedMass;
    }

    /// <summary>The removable modules installed in a bonded harness, for saving them between rounds.</summary>
    public List<EntityUid> GetModules(EntityUid harness)
    {
        var modules = new List<EntityUid>();
        if (!HasComp<WGProteanBondedHarnessComponent>(harness) || !TryComp(harness, out ModSuitComponent? suit))
            return modules;

        foreach (var module in suit.ModulesContainer.ContainedEntities)
        {
            if (TryComp(module, out ModModuleComponent? comp) && comp.Removable)
                modules.Add(module);
        }

        return modules;
    }

    private void ScheduleIdle(Entity<WGProteanBondedComponent> ent)
    {
        var min = ent.Comp.IdleMin.TotalSeconds;
        var max = Math.Max(min, ent.Comp.IdleMax.TotalSeconds);
        ent.Comp.NextIdle = _timing.CurTime + TimeSpan.FromSeconds(min + _random.NextDouble() * (max - min));
    }
}
