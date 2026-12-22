using System.Linq;
using Content.Server._WG.Augments;
using Content.Server.Nutrition.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean's nanomass, kept as the charge of its seed's battery (<see cref="WGProteanSeedComponent"/>): upkeep,
/// healing, slurry, running thin, EMP, absorbing materials and being fed, and the traces materials leave. Tuning is
/// on <see cref="WGNanomassComponent"/>, the diet in <see cref="WGProteanDietPrototype"/>. Every mass change ends
/// in <see cref="Refresh"/>, which keeps the thin state and the alert in step with the battery.
/// </summary>
public sealed partial class WGNanomassSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGProteanControlledSystem _controlled = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;

    /// <summary>Slurry this close to a new spill takes its mass instead of a second puddle.</summary>
    private const float SlurryMergeRange = 0.5f;

    /// <summary>Slurry this close to a Protean standing still counts as under it.</summary>
    private const float UnderfootRange = 0.4f;

    /// <summary>A body this close to full takes no further bite by itself.</summary>
    private const float FullMargin = 1f;

    /// <summary>Every MODsuit plating carries a tag with one of these prefixes naming its theme.</summary>
    private static readonly string[] PlatingTagPrefixes = { "ModsuitPlating", "WGModsuitPlating" };

    private readonly HashSet<Entity<WGProteanSlurryComponent>> _slurry = new();
    private readonly HashSet<ProtoId<TagPrototype>> _platingTags = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeShare();

        CachePlatingTags();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        SubscribeLocalEvent<WGNanomassComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGNanomassComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGNanomassComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<WGNanomassComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<WGNanomassComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<WGNanomassComponent, GetVerbsEvent<InnateVerb>>(OnInnateVerbs);
        SubscribeLocalEvent<WGNanomassComponent, GetVerbsEvent<InteractionVerb>>(OnInteractionVerbs);
        SubscribeLocalEvent<WGNanomassComponent, WGProteanAbsorbDoAfterEvent>(OnAbsorbDoAfter);
        SubscribeLocalEvent<WGProteanSlurryComponent, StepTriggerAttemptEvent>(OnSlurryStepAttempt);
        SubscribeLocalEvent<WGProteanSlurryComponent, StepTriggeredOffEvent>(OnSlurryStepped);
        SubscribeLocalEvent<WGProteanSlurryComponent, InteractUsingEvent>(OnSlurryInteractUsing);
        SubscribeLocalEvent<WGProteanSlurryComponent, WGProteanMopDoAfterEvent>(OnSlurryMopped);
        SubscribeLocalEvent<WGProteanTraceComponent, StatusEffectAppliedEvent>(OnTraceApplied);
        SubscribeLocalEvent<WGProteanTraceComponent, StatusEffectRemovedEvent>(OnTraceRemoved);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<TagPrototype>())
            CachePlatingTags();
    }

    private void CachePlatingTags()
    {
        _platingTags.Clear();
        foreach (var tag in _proto.EnumeratePrototypes<TagPrototype>())
        {
            if (PlatingTagPrefixes.Any(prefix => tag.ID.StartsWith(prefix, StringComparison.Ordinal)))
                _platingTags.Add(tag.ID);
        }
    }

    private void OnMapInit(Entity<WGNanomassComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;
        Refresh(ent);
    }

    /// <summary>Whoever wore it has no figure left to show.</summary>
    private void OnShutdown(Entity<WGNanomassComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.SuitGaugeOn is { } on && !TerminatingOrDeleted(on))
            _alerts.ClearAlert(on, ent.Comp.SuitAlert);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGNanomassComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextUpdate)
                continue;

            comp.NextUpdate = now + comp.UpdateInterval;
            Tick((uid, comp), (float) comp.UpdateInterval.TotalSeconds, now);
        }
    }

    /// <summary>
    /// One update covering <paramref name="seconds"/>: upkeep (scaled by traces, divided while pooled), digestion
    /// from being fed, then healing when the Protean is above the heal threshold and past the delay since its last
    /// hit. Healing never spends mass below the threshold; digestion spends none.
    /// </summary>
    private void Tick(Entity<WGNanomassComponent> ent, float seconds, TimeSpan now)
    {
        // A seed on the floor holds what it is given; only a body costs upkeep.
        if (HasComp<WGProteanDormantComponent>(ent) || GetSeed(ent) is not { } seed)
            return;

        var traces = Traces(ent);
        var upkeep = ent.Comp.Upkeep * traces.Upkeep * seconds;
        if (ent.Comp.Pooled)
            upkeep /= ent.Comp.PooledUpkeepDivisor;
        if (_harness.GetHarness(ent) is { } harness)
            upkeep *= _harness.ContactScale(harness.Comp1);
        _battery.UseCharge(seed, upkeep, seed.Comp);
        Digest(ent, seconds, now);

        if (seed.Comp.CurrentCharge > ent.Comp.HealThreshold
            && now >= ent.Comp.LastHit + ent.Comp.HealDelay
            && TryComp(ent, out DamageableComponent? damageable)
            && damageable.TotalDamage > FixedPoint2.Zero)
        {
            var room = (seed.Comp.CurrentCharge - ent.Comp.HealThreshold) / ent.Comp.HealCost;
            var healed = Heal((ent, damageable), Math.Min(ent.Comp.HealRate * traces.Heal * seconds, room));
            _battery.UseCharge(seed, healed * ent.Comp.HealCost, seed.Comp);
        }

        ReclaimUnderfoot(ent, seed);
        Refresh(ent);
    }

    /// <summary>
    /// Heals from <see cref="WGNanomassComponent.Digesting"/>, at a rate that climbs from nothing to
    /// <see cref="WGNanomassComponent.DigestRate"/> over <see cref="WGNanomassComponent.DigestRamp"/>.
    /// </summary>
    private void Digest(Entity<WGNanomassComponent> ent, float seconds, TimeSpan now)
    {
        if (ent.Comp.Digesting <= 0f)
            return;

        if (!TryComp(ent, out DamageableComponent? damageable) || damageable.TotalDamage <= FixedPoint2.Zero)
        {
            ent.Comp.Digesting = 0f;
            return;
        }

        var ramp = (float) Math.Clamp((now - ent.Comp.DigestStart) / ent.Comp.DigestRamp, 0d, 1d);
        var amount = Math.Min(ent.Comp.Digesting, ent.Comp.DigestRate * ramp * seconds);
        Heal((ent, damageable), amount);
        ent.Comp.Digesting -= amount;
    }

    /// <summary>The Protean's seed and its battery: the organ in its body, or the seed a collapsed one is inside.</summary>
    public Entity<BatteryComponent>? GetSeed(EntityUid protean)
    {
        if (TryComp(protean, out WGProteanDormantComponent? dormant))
        {
            if (TryComp(dormant.Seed, out BatteryComponent? stored))
                return (dormant.Seed, stored);
            return null;
        }

        // Resolving a missing body logs an error; a nanomass holder may have none (tests add the component alone).
        if (!TryComp(protean, out BodyComponent? body)
            || !_body.TryGetBodyOrganEntityComps<WGProteanSeedComponent>((protean, body), out var seeds))
            return null;

        foreach (var seed in seeds)
        {
            if (TryComp(seed, out BatteryComponent? battery))
                return (seed.Owner, battery);
        }

        return null;
    }

    /// <summary>Current nanomass, or 0 without a seed.</summary>
    public float GetMass(EntityUid protean)
    {
        return GetSeed(protean)?.Comp.CurrentCharge ?? 0f;
    }

    /// <summary>Sets nanomass directly, clamped to the seed's capacity.</summary>
    public void SetMass(Entity<WGNanomassComponent?> ent, float mass)
    {
        if (!Resolve(ent, ref ent.Comp) || GetSeed(ent) is not { } seed)
            return;

        _battery.SetCharge(seed, mass, seed.Comp);
        Refresh((ent, ent.Comp));
    }

    /// <summary>Takes mass from a Protean, as much as it has.</summary>
    public void SpendMass(Entity<WGNanomassComponent?> ent, float mass)
    {
        if (!Resolve(ent, ref ent.Comp, false) || GetSeed(ent) is not { } seed)
            return;

        _battery.UseCharge(seed, mass, seed.Comp);
        Refresh((ent, ent.Comp));
    }

    /// <summary>How much of its usual mass a Protean's harness draws.</summary>
    public float ModuleDraw(EntityUid protean)
    {
        var draw = 1f;
        foreach (var trace in _status.EnumerateStatusEffects<WGProteanTraceComponent>(protean))
        {
            draw *= trace.Comp2.Modules;
        }

        return draw;
    }

    /// <summary>How much of its usual time a Protean takes to change shape or plates.</summary>
    public float ShiftSpeed(EntityUid protean)
    {
        var time = 1f;
        foreach (var trace in _status.EnumerateStatusEffects<WGProteanTraceComponent>(protean))
        {
            time *= trace.Comp2.Shift;
        }

        return time;
    }

    private void GoSlack(EntityUid protean, bool dropPlates)
    {
        var ev = new WGProteanSlackEvent(dropPlates);
        RaiseLocalEvent(protean, ref ev);
    }

    /// <summary>Heals up to the amount, spread over the damage the body has; returns how much it healed.</summary>
    private float Heal(Entity<DamageableComponent> ent, float amount)
    {
        var total = ent.Comp.TotalDamage;
        if (amount <= 0f || total <= FixedPoint2.Zero)
            return 0f;

        amount = Math.Min(amount, total.Float());
        var heal = new DamageSpecifier();
        foreach (var (type, value) in ent.Comp.Damage.DamageDict)
        {
            if (value > FixedPoint2.Zero)
                heal.DamageDict[type] = -value * amount / total;
        }

        var before = ent.Comp.TotalDamage;
        _damageable.TryChangeDamage(ent, heal, ignoreResistances: true, interruptsDoAfters: false, damageable: ent.Comp);
        return Math.Max(0f, (before - ent.Comp.TotalDamage).Float());
    }

    /// <summary>
    /// Sets running thin, the speed that goes with it and the HUD alert from the current mass. Called after every
    /// change to the seed's charge. Returns the line for running thin, or for falling below the heal threshold, on the
    /// step into it; with <paramref name="announce"/> it also shows it, else the caller folds that line into its own
    /// popup so two don't stack.
    /// </summary>
    private LocId? Refresh(Entity<WGNanomassComponent> ent, bool announce = true)
    {
        if (GetSeed(ent) is not { } seed)
            return null;

        var mass = seed.Comp.CurrentCharge;
        var thin = mass < ent.Comp.ThinThreshold;
        LocId? fell = null;
        var girth = (byte) Math.Clamp(MathF.Round(mass / WGNanomassComponent.GirthStep), 0f, byte.MaxValue);
        if (girth != ent.Comp.Girth)
        {
            ent.Comp.Girth = girth;
            Dirty(ent);
        }

        if (thin != ent.Comp.Thin)
        {
            ent.Comp.Thin = thin;
            Dirty(ent);
            _speed.RefreshMovementSpeedModifiers(ent);
            if (thin)
                fell = "wg-protean-mass-starving";
        }

        var cannotHeal = mass < ent.Comp.HealThreshold;
        if (cannotHeal && !ent.Comp.CannotHeal)
            fell ??= "wg-protean-mass-no-heal";
        ent.Comp.CannotHeal = cannotHeal;

        if (fell is { } line && announce && !HasComp<WGProteanDormantComponent>(ent))
        {
            _seats.Tell(ent, Loc.GetString(line), PopupType.MediumCaution);
        }

        ShowGauge(ent.AsNullable());
        if (thin)
            GoSlack(ent, true);

        return fell;
    }

    /// <summary>
    /// Shows the HUD gauge on the Protean and on wherever its player is, a driven host or the pet. A Protean host being
    /// driven shows its rider's instead of its own.
    /// </summary>
    public void ShowGauge(Entity<WGNanomassComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || GetSeed(ent) is not { } seed)
            return;

        ShowSuitGauge((ent, ent.Comp), seed.Comp);

        // A seed shows its own alert: these would call it slow and plated.
        if (HasComp<WGProteanDormantComponent>(ent))
        {
            _alerts.ClearAlert(ent, ent.Comp.MassAlert);
            _alerts.ClearAlert(ent, ent.Comp.ThinAlert);
            return;
        }

        if (!_controlled.IsDriven(ent))
            ShowGaugeOn(ent.Owner, ent.Comp, seed.Comp);

        var seat = _seats.Seat(ent);
        if (seat != ent.Owner)
            ShowGaugeOn(seat, ent.Comp, seed.Comp);
    }

    /// <summary>
    /// Shows the figure on whoever wears the Protean: their suit runs on it and shows no power. A Protean carrying another,
    /// and a host it is driving, have a figure already.
    /// </summary>
    private void ShowSuitGauge(Entity<WGNanomassComponent> ent, BatteryComponent battery)
    {
        EntityUid? on = !HasComp<WGProteanDormantComponent>(ent)
                        && _harness.GetHarness(ent) is { } harness
                        && harness.Comp2.Wearer is { } wearer
                        && !HasComp<WGNanomassComponent>(wearer)
                        && !_controlled.IsDriven(wearer)
            ? wearer
            : null;

        if (ent.Comp.SuitGaugeOn is { } old && old != on && !TerminatingOrDeleted(old))
            _alerts.ClearAlert(old, ent.Comp.SuitAlert);

        ent.Comp.SuitGaugeOn = on;
        if (on is { } shown)
            _alerts.ShowAlert(shown, ent.Comp.SuitAlert, Level(battery));
    }

    /// <summary>How full the figure is, from 0 to 10.</summary>
    private static short Level(BatteryComponent battery)
    {
        return (short) Math.Clamp(MathF.Round(battery.CurrentCharge / Math.Max(battery.MaxCharge, 1f) * 10f), 0f, 10f);
    }

    private void ShowGaugeOn(EntityUid body, WGNanomassComponent comp, BatteryComponent battery)
    {
        if (comp.Thin)
        {
            _alerts.ClearAlert(body, comp.MassAlert);
            _alerts.ShowAlert(body, comp.ThinAlert);
            return;
        }

        _alerts.ClearAlert(body, comp.ThinAlert);
        _alerts.ShowAlert(body, comp.MassAlert, Level(battery));
    }

    /// <summary>Takes a Protean's gauge off a body its player has left, and gives a Protean host its own back.</summary>
    public void ClearGauge(Entity<WGNanomassComponent?> protean, EntityUid body)
    {
        if (!Resolve(protean, ref protean.Comp, false))
            return;

        _alerts.ClearAlert(body, protean.Comp.MassAlert);
        _alerts.ClearAlert(body, protean.Comp.ThinAlert);
        ShowGauge(body);
    }

    /// <summary>
    /// A hit sheds <see cref="WGNanomassComponent.SlurryPerDamage"/> mass a point as slurry at the Protean's feet and
    /// restarts the heal delay and the digestion ramp. Healing lowers damage too, which this ignores.
    /// </summary>
    private void OnDamageChanged(Entity<WGNanomassComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;

        var taken = delta.DamageDict.Values.Where(v => v > FixedPoint2.Zero).Sum(v => v.Float());
        if (taken <= 0f)
            return;

        ent.Comp.LastHit = _timing.CurTime;
        ent.Comp.DigestStart = _timing.CurTime;
        if (GetSeed(ent) is not { } seed)
            return;

        var shed = -_battery.UseCharge(seed, taken * ent.Comp.SlurryPerDamage, seed.Comp);
        if (shed > 0f)
            SpillSlurry(_transform.GetMoverCoordinates(ent), ent.Comp.SlurryPrototype, shed);

        Refresh(ent);
    }

    /// <summary>Adds the mass to slurry already on the spot, or spills new slurry carrying it.</summary>
    public EntityUid SpillSlurry(EntityCoordinates coordinates, EntProtoId prototype, float mass)
    {
        _slurry.Clear();
        _lookup.GetEntitiesInRange(coordinates, SlurryMergeRange, _slurry, LookupFlags.Uncontained);
        foreach (var existing in _slurry)
        {
            existing.Comp.Mass += mass;
            return existing;
        }

        var spilled = SpawnAttachedTo(prototype, coordinates);
        EnsureComp<WGProteanSlurryComponent>(spilled).Mass = mass;
        return spilled;
    }

    /// <summary>Slurry triggers only for Proteans; everyone else walks over it.</summary>
    private void OnSlurryStepAttempt(Entity<WGProteanSlurryComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue |= HasComp<WGNanomassComponent>(args.Tripper);
    }

    private void OnSlurryStepped(Entity<WGProteanSlurryComponent> ent, ref StepTriggeredOffEvent args)
    {
        if (TryComp(args.Tripper, out WGNanomassComponent? nanomass) && CanReclaim(nanomass))
            Reclaim(ent, args.Tripper);
    }

    /// <summary>Nothing comes back until <see cref="WGNanomassComponent.ReclaimDelay"/> after the last hit.</summary>
    private bool CanReclaim(WGNanomassComponent nanomass)
    {
        return _timing.CurTime >= nanomass.LastHit + nanomass.ReclaimDelay;
    }

    /// <summary>Takes back slurry a Protean was already standing on when it could first have it.</summary>
    private void ReclaimUnderfoot(Entity<WGNanomassComponent> ent, Entity<BatteryComponent> seed)
    {
        if (!CanReclaim(ent.Comp) || _container.IsEntityInContainer(ent))
            return;

        _slurry.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, UnderfootRange, _slurry, LookupFlags.Uncontained);
        foreach (var slurry in _slurry)
        {
            // A nearly full body would otherwise sip at it every second, as upkeep makes room.
            if (seed.Comp.MaxCharge - seed.Comp.CurrentCharge >= MathF.Min(1f, slurry.Comp.Mass))
                Reclaim(slurry, ent);
        }
    }

    /// <summary>Takes back every slurry within <paramref name="range"/> of the spot; true if any came back.</summary>
    public bool GatherSlurry(EntityUid protean, MapCoordinates around, float range)
    {
        _slurry.Clear();
        _lookup.GetEntitiesInRange(around, range, _slurry, LookupFlags.Uncontained);
        var gathered = false;
        foreach (var slurry in _slurry)
        {
            gathered |= Reclaim(slurry, protean, popup: false);
        }

        return gathered;
    }

    /// <summary>Draws up to <paramref name="amount"/> mass out of the slurry within <paramref name="range"/> of the spot.</summary>
    public void DrawSlurry(EntityUid protean, MapCoordinates around, float range, float amount)
    {
        _slurry.Clear();
        _lookup.GetEntitiesInRange(around, range, _slurry, LookupFlags.Uncontained);
        foreach (var slurry in _slurry)
        {
            if (amount <= 0f)
                return;

            var before = slurry.Comp.Mass;
            Reclaim(slurry, protean, popup: false, limit: amount);
            amount -= before - slurry.Comp.Mass;
        }
    }

    /// <summary>A Protean takes back the slurry's mass, as much as it holds or <paramref name="limit"/>; what's left stays on the floor.</summary>
    public bool Reclaim(Entity<WGProteanSlurryComponent> slurry, EntityUid protean, bool popup = true, float limit = float.MaxValue)
    {
        if (!TryComp(protean, out WGNanomassComponent? nanomass) || GetSeed(protean) is not { } seed)
            return false;

        var taken = Math.Min(limit, Math.Min(slurry.Comp.Mass, seed.Comp.MaxCharge - seed.Comp.CurrentCharge));
        if (taken <= 0f)
            return false;

        _battery.SetCharge(seed, seed.Comp.CurrentCharge + taken, seed.Comp);
        slurry.Comp.Mass -= taken;
        if (slurry.Comp.Mass <= 0.01f)
            QueueDel(slurry);

        if (popup && _timing.CurTime >= nanomass.NextReclaimPopup)
        {
            nanomass.NextReclaimPopup = _timing.CurTime + nanomass.ReclaimPopupInterval;
            _popup.PopupEntity(Loc.GetString("wg-protean-slurry-reclaim"), protean, protean);
            _sounds.Play(protean, WGProteanSound.Reclaim);
        }

        Refresh((protean, nanomass));
        return true;
    }

    /// <summary>Applies the traces' damage multipliers after the species' own modifier set.</summary>
    private void OnDamageModify(Entity<WGNanomassComponent> ent, ref DamageModifyEvent args)
    {
        var traces = Traces(ent);
        if (traces.Damage != 1f)
            args.Damage *= traces.Damage;

        if (traces.Heat != 1f && args.Damage.DamageDict.TryGetValue("Heat", out var heat))
            args.Damage.DamageDict["Heat"] = heat * traces.Heat;
    }

    /// <summary>
    /// Burns <see cref="WGNanomassComponent.EmpHeavyBurn"/> or <see cref="WGNanomassComponent.EmpLightBurn"/> mass,
    /// by whether the pulse drains at least <see cref="WGNanomassComponent.EmpHeavyEnergy"/>, and knocks the Protean
    /// down. The seed itself refuses the pulse (<see cref="WGProteanSystem"/>).
    /// </summary>
    private void OnEmp(Entity<WGNanomassComponent> ent, ref EmpPulseEvent args)
    {
        if (HasComp<WGProteanDormantComponent>(ent))
            return;

        args.Affected = true;
        var heavy = args.EnergyConsumption >= ent.Comp.EmpHeavyEnergy;
        if (GetSeed(ent) is { } seed)
            _battery.UseCharge(seed, heavy ? ent.Comp.EmpHeavyBurn : ent.Comp.EmpLightBurn, seed.Comp);

        GoSlack(ent, false);
        _stun.TryKnockdown(ent, ent.Comp.EmpStagger, true);
        var message = Loc.GetString(heavy ? "wg-protean-emp" : "wg-protean-emp-light");
        if (Refresh(ent, announce: false) is { } fell)
            message += "\n" + Loc.GetString(fell);
        _seats.Tell(ent, message, PopupType.MediumCaution);
    }

    /// <summary>The Protean's own Absorb verb, on items nearby or in hand. Innate verbs are raised on the user.</summary>
    private void OnInnateVerbs(Entity<WGNanomassComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !Absorbable(ent, args.Target))
            return;

        var user = args.User;
        var item = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-protean-absorb-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () => StartAbsorb((user, ent.Comp), item, null),
        });
    }

    /// <summary>Someone else's Feed verb on the Protean, offered for the item in their active hand.</summary>
    private void OnInteractionVerbs(Entity<WGNanomassComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddShareVerb(ent, ref args);
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner || args.Using is not { } item
            || !Absorbable(ent, item))
            return;

        var protean = ent.Owner;
        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-protean-feed-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Act = () => StartAbsorb((protean, ent.Comp), item, user),
        });
    }

    /// <summary>Whether the verb shows: anything with a material in the diet, and living things, which are refused.</summary>
    public bool Absorbable(Entity<WGNanomassComponent> ent, EntityUid item)
    {
        return HasComp<MobStateComponent>(item) || YieldPerItem(ent, item, out _) > 0f;
    }

    /// <summary>Mass one item (one of a stack) gives, and the traces its materials leave.</summary>
    private float YieldPerItem(Entity<WGNanomassComponent> ent, EntityUid item, out List<EntProtoId> traces)
    {
        traces = new List<EntProtoId>();
        // Food gives only a trace: a Protean eats for the taste, not to live on it.
        var food = HasComp<FoodComponent>(item) ? ent.Comp.FoodMass : 0f;
        if (!TryComp(item, out PhysicalCompositionComponent? composition)
            || !_proto.TryIndex(ent.Comp.Diet, out var diet))
            return food;

        var mass = 0f;
        foreach (var (material, units) in composition.MaterialComposition)
        {
            if (!diet.Materials.TryGetValue(material, out var entry))
                continue;

            mass += units * entry.Mass;
            if (entry.Trace is { } trace)
                traces.Add(trace);
        }

        return mass > 0f ? mass : food;
    }

    /// <summary>
    /// Starts absorbing the item, which takes <see cref="WGNanomassComponent.AbsorbDelay"/> a bite, or
    /// <see cref="WGNanomassComponent.FeedDelay"/> when a feeder holds it out. <paramref name="at"/> is what the feeder
    /// reaches for, the Protean itself by default. Refusals are told at once.
    /// </summary>
    public bool StartAbsorb(Entity<WGNanomassComponent> ent, EntityUid item, EntityUid? feeder, EntityUid? at = null)
    {
        if (!CanAbsorb(ent, item, feeder, out var seed, out _))
            return false;

        var user = feeder ?? ent.Owner;
        var args = new DoAfterArgs(EntityManager, user, feeder == null ? BiteDelay(ent, item, seed) : ent.Comp.FeedDelay,
            new WGProteanAbsorbDoAfterEvent(), ent, target: feeder == null ? item : at ?? ent.Owner, used: item)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = feeder != null,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        if (feeder is { } who)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-feed-start-target", ("user", Identity.Entity(who, EntityManager)),
                ("item", Identity.Entity(item, EntityManager))), ent, ent);
        }

        return true;
    }

    private void OnAbsorbDoAfter(Entity<WGNanomassComponent> ent, ref WGProteanAbsorbDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item)
            return;

        args.Handled = true;
        if (args.User != ent.Owner)
        {
            TryAbsorb(ent, item, args.User);
            return;
        }

        args.Repeat = TryAbsorb(ent, item, null, args)
                      && !TerminatingOrDeleted(item)
                      && !EntityManager.IsQueuedForDeletion(item)
                      && GetSeed(ent) is { } seed
                      && seed.Comp.MaxCharge - seed.Comp.CurrentCharge > FullMargin;
    }

    /// <summary>One bite's time, or as many as it takes to get through an item too big for one.</summary>
    private TimeSpan BiteDelay(Entity<WGNanomassComponent> ent, EntityUid item, Entity<BatteryComponent> seed)
    {
        var mass = MathF.Min(YieldPerItem(ent, item, out _), seed.Comp.MaxCharge - seed.Comp.CurrentCharge);
        return ent.Comp.AbsorbDelay * MathF.Max(1f, MathF.Ceiling(mass / ent.Comp.AbsorbBite));
    }

    /// <summary>
    /// Whether the item can go in now, telling whoever holds it why not. Refuses the living, filled containers, owned
    /// or keyed items, MODsuit modules and platings, anything anchored or fixed in place, and anything past a full body.
    /// </summary>
    private bool CanAbsorb(Entity<WGNanomassComponent> ent, EntityUid item, EntityUid? feeder,
        out Entity<BatteryComponent> seed, out WGProteanDietPrototype diet)
    {
        seed = default;
        diet = default!;
        var told = feeder ?? ent.Owner;
        var dormant = CompOrNull<WGProteanDormantComponent>(ent);
        var anchor = dormant?.Seed ?? ent.Owner;
        if (Refusal(ent, item) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(InWordsFor(feeder, refusal)), anchor, told);
            return false;
        }

        if (GetSeed(ent) is not { } found || !_proto.TryIndex(ent.Comp.Diet, out var index)
            || YieldPerItem(ent, item, out _) <= 0f)
            return false;

        seed = found;
        diet = index;
        if (seed.Comp.MaxCharge - seed.Comp.CurrentCharge <= 0.01f)
        {
            _popup.PopupEntity(Loc.GetString(InWordsFor(feeder, "wg-protean-absorb-full")), anchor, told);
            return false;
        }

        return true;
    }

    /// <summary>A refusal as a feeder reads it: every <c>wg-protean-absorb-</c> refusal has a <c>wg-protean-feed-</c> one.</summary>
    private static string InWordsFor(EntityUid? feeder, LocId line)
    {
        return feeder == null ? line.Id : line.Id.Replace("wg-protean-absorb-", "wg-protean-feed-");
    }

    /// <summary>
    /// Absorbs the item, or as much of a stack as fits, into the Protean at once; the do-after from
    /// <see cref="StartAbsorb"/> ends here. With a feeder it is someone else's hand, and the Protean digests
    /// <see cref="WGNanomassComponent.FedHeal"/> healing over the next seconds. With a <paramref name="bite"/> it takes
    /// no more than <see cref="WGNanomassComponent.AbsorbBite"/> of a stack, and only the first bite says so.
    /// </summary>
    public bool TryAbsorb(Entity<WGNanomassComponent> ent, EntityUid item, EntityUid? feeder, WGProteanAbsorbDoAfterEvent? bite = null)
    {
        if (!CanAbsorb(ent, item, feeder, out var seed, out var diet))
            return false;

        var dormant = CompOrNull<WGProteanDormantComponent>(ent);
        var anchor = dormant?.Seed ?? ent.Owner;
        var perItem = YieldPerItem(ent, item, out var traces);
        var room = seed.Comp.MaxCharge - seed.Comp.CurrentCharge;
        var count = _stacks.GetCount(item);
        var taken = Math.Clamp((int) MathF.Ceiling(room / perItem), 1, count);
        if (bite != null)
        {
            // Whole sheets don't divide into bites, so what one falls short by goes on the next.
            var allowed = ent.Comp.AbsorbBite + bite.Carry;
            taken = Math.Clamp((int) MathF.Floor(allowed / perItem + 0.001f), 1, taken);
            bite.Carry = MathF.Max(0f, allowed - perItem * taken);
        }

        var gained = Math.Min(room, perItem * taken);
        var itemName = Identity.Entity(item, EntityManager);

        _battery.SetCharge(seed, seed.Comp.CurrentCharge + gained, seed.Comp);
        if (_timing.CurTime >= ent.Comp.NextAbsorbSound)
        {
            // Longer than a bite, so it isn't started again over itself.
            ent.Comp.NextAbsorbSound = _timing.CurTime + ent.Comp.AbsorbSoundTime;
            _sounds.Play(anchor, WGProteanSound.Absorb);
        }

        foreach (var trace in traces.Distinct())
        {
            _status.TrySetStatusEffectDuration(ent, trace, diet.TraceDuration);
        }

        // The Protean gets one popup: two at once on the same entity draw over each other.
        string? own = null;
        if (feeder is { } user)
        {
            if (dormant == null && !HasComp<FoodComponent>(item))
            {
                if (ent.Comp.Digesting <= 0f)
                    ent.Comp.DigestStart = _timing.CurTime;
                ent.Comp.Digesting = Math.Min(ent.Comp.Digesting + ent.Comp.FedHeal, ent.Comp.DigestMax);
            }

            own = Loc.GetString("wg-protean-fed-self", ("user", Identity.Entity(user, EntityManager)), ("item", itemName));
            var fed = dormant != null
                ? Loc.GetString("wg-protean-core-feed", ("item", itemName))
                : _harness.GetHarness(ent)?.Comp1.Host == user
                ? Loc.GetString("wg-protean-host-feed", ("item", itemName))
                : Loc.GetString("wg-protean-fed-user", ("item", itemName), ("target", Identity.Entity(ent, EntityManager)));
            _popup.PopupEntity(fed, anchor, user);
        }
        else if (bite is not { Bites: > 0 })
        {
            own = Loc.GetString("wg-protean-absorb-self", ("item", itemName));
            _popup.PopupEntity(Loc.GetString("wg-protean-absorb-others", ("user", Identity.Entity(ent, EntityManager)), ("item", itemName)),
                ent, Filter.PvsExcept(ent), true);
        }

        if (bite != null)
            bite.Bites++;

        if (seed.Comp.CurrentCharge >= seed.Comp.MaxCharge - (bite == null ? 0.01f : FullMargin))
            own = (own == null ? "" : own + "\n") + Loc.GetString("wg-protean-mass-full");
        if (own != null)
            _popup.PopupEntity(own, ent, ent);

        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(feeder ?? ent.Owner):user} had {ToPrettyString(ent.Owner):protean} absorb {taken} of {ToPrettyString(item):item} for {gained:F1} mass");

        if (taken >= count)
            QueueDel(item);
        else
            _stacks.Use(item, taken);

        Refresh(ent);
        var fedEvent = new WGProteanFedEvent(feeder, gained);
        RaiseLocalEvent(ent, ref fedEvent);
        return true;
    }

    /// <summary>Why the item can't be absorbed, or null when it can.</summary>
    private LocId? Refusal(Entity<WGNanomassComponent> ent, EntityUid item)
    {
        if (HasComp<MobStateComponent>(item)
            || HasComp<BodyComponent>(item)
            || TryComp(item, out MindContainerComponent? mind) && mind.HasMind)
            return "wg-protean-absorb-refuse-living";

        if (HasComp<WGAugmentPaidComponent>(item) || _whitelist.IsBlacklistPass(ent.Comp.AbsorbBlacklist, item))
            return "wg-protean-absorb-refuse-owned";

        if (HasComp<ModModuleComponent>(item))
            return "wg-protean-absorb-refuse-module";

        if (_tags.HasAnyTag(item, _platingTags))
            return "wg-protean-absorb-refuse-plating";

        if (Transform(item).Anchored
            || TryComp(item, out PhysicsComponent? physics) && physics.BodyType == BodyType.Static)
            return "wg-protean-absorb-refuse-anchored";

        // Solutions sit in containers too (a sheet's extractable reagents); only held things count.
        if (TryComp(item, out ContainerManagerComponent? containers)
            && containers.Containers.Values.Any(c => c.ContainedEntities.Any(e => !HasComp<SolutionComponent>(e))))
            return "wg-protean-absorb-refuse-container";

        return null;
    }

    /// <summary>The combined effect of the traces on the Protean.</summary>
    private (float Upkeep, float Heal, float Damage, float Heat) Traces(EntityUid protean)
    {
        var result = (Upkeep: 1f, Heal: 1f, Damage: 1f, Heat: 1f);
        foreach (var trace in _status.EnumerateStatusEffects<WGProteanTraceComponent>(protean))
        {
            result.Upkeep *= trace.Comp2.Upkeep;
            result.Heal *= trace.Comp2.Heal;
            result.Damage *= trace.Comp2.Damage;
            result.Heat *= trace.Comp2.Heat;
        }

        return result;
    }

    /// <summary>A glowing trace lights the Protean, unless it already has a light of its own, which is left alone.</summary>
    private void OnTraceApplied(Entity<WGProteanTraceComponent> ent, ref StatusEffectAppliedEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(args.Target);
        if (ent.Comp.Name != null && TryComp(args.Target, out WGNanomassComponent? nanomass))
            _alerts.ShowAlert(args.Target, nanomass.TraceAlert);

        if (ent.Comp.Glow is not { } color || HasComp<PointLightComponent>(args.Target))
            return;

        var light = _lights.EnsureLight(args.Target);
        _lights.SetColor(args.Target, color, light);
        _lights.SetRadius(args.Target, ent.Comp.GlowRadius, light);
        EnsureComp<WGProteanGlowComponent>(args.Target);
    }

    /// <summary>Removes the light only if a trace added it (<see cref="WGProteanGlowComponent"/>).</summary>
    private void OnTraceRemoved(Entity<WGProteanTraceComponent> ent, ref StatusEffectRemovedEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(args.Target);
        if (ent.Comp.Name != null
            && TryComp(args.Target, out WGNanomassComponent? nanomass)
            && !_status.EnumerateStatusEffects<WGProteanTraceComponent>(args.Target).Any(t => t.Owner != ent.Owner && t.Comp2.Name != null))
            _alerts.ClearAlert(args.Target, nanomass.TraceAlert);

        if (ent.Comp.Glow == null || !RemComp<WGProteanGlowComponent>(args.Target))
            return;

        RemComp<PointLightComponent>(args.Target);
    }
}
