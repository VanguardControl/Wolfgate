using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.DeviceLinking.Components;
using Content.Server.Mind;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Server.Temperature.Components;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Physics;
using Content.Shared.Polymorph;
using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A Protean's other shapes. The puddle and the animals are polymorphs: the body waits paused, so its upkeep is
/// charged here against its seed; a shape that is destroyed brings the body back, collapsed. Copying an object is the
/// chameleon projector's disguise, through a hidden projector kept inside the Protean. Every change costs mass, logs
/// for admins and leaves behind what doesn't fit, and is checked first so a refused change costs nothing.
/// </summary>
public sealed partial class WGProteanFormsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _mobThreshold = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _container = default!;
    [Dependency] private SharedChameleonProjectorSystem _projector = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WeldableSystem _weldable = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanCollapseSystem _collapse = default!;
    [Dependency] private WGProteanHarnessSystem _harness = default!;
    [Dependency] private WGProteanLookSystem _look = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;

    private static readonly EntProtoId PuddleAction = "ActionWGProteanPuddle";
    private static readonly EntProtoId AnimalAction = "ActionWGProteanMimicAnimal";
    private static readonly EntProtoId SeepAction = "ActionWGProteanSeep";
    private static readonly TimeSpan UpkeepInterval = TimeSpan.FromSeconds(1);

    /// <summary>Slots that hold something carried rather than worn.</summary>
    private const SlotFlags CarryingSlots = SlotFlags.POCKET | SlotFlags.BELT | SlotFlags.SUITSTORAGE;

    /// <summary>Turns any pressure below one atmosphere into one.</summary>
    private const float NoLowPressure = 10000f;

    /// <summary>No temperature is this cold.</summary>
    private const float NoCold = -1_000_000f;

    private TimeSpan _nextUpkeep;

    /// <summary>Bodies whose shape was destroyed this tick; they collapse on the next update, outside the deletion.</summary>
    private readonly HashSet<EntityUid> _shapeLost = new();

    /// <summary>Copies given away this tick; they break on the next update, since the hit may still be running through the disguise.</summary>
    private readonly HashSet<EntityUid> _givenAway = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanFormsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanPuddleActionEvent>(OnPuddleAction);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanMimicObjectActionEvent>(OnMimicObject);
        SubscribeLocalEvent<WGProteanFormsComponent, WGProteanMimicAnimalActionEvent>(OnMimicAnimal);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanPuddleActionEvent>(OnPuddleAgain);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanMimicAnimalActionEvent>(OnAnimalAgain);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanSeepActionEvent>(OnSeep);
        SubscribeLocalEvent<WGProteanFormComponent, WGProteanSeepDoAfterEvent>(OnSeeped);
        // Before the mind system ghosts whoever is in the shape, so the mind can go back to the body.
        SubscribeLocalEvent<WGProteanFormComponent, EntityTerminatingEvent>(OnFormTerminating, before: [typeof(MindSystem)]);
        SubscribeLocalEvent<WGProteanFormComponent, PolymorphedEvent>(OnFormReverted);
        SubscribeLocalEvent<ChameleonDisguiseComponent, ExaminedEvent>(OnDisguiseExamined);
        SubscribeLocalEvent<WGProteanMimicComponent, DamageChangedEvent>(OnMimicHurt);
        SubscribeLocalEvent<WGProteanMimicComponent, MeleeAttackEvent>(OnMimicAttack);
        SubscribeLocalEvent<WGProteanMimicComponent, SelfBeforeGunShotEvent>(OnMimicShoot);
        SubscribeLocalEvent<WGProteanMimicComponent, BeforeThrowEvent>(OnMimicThrow);
    }

    private void OnMapInit(Entity<WGProteanFormsComponent> ent, ref MapInitEvent args)
    {
        foreach (var proto in ent.Comp.Actions)
        {
            EntityUid? action = null;
            if (_actions.AddAction(ent, ref action, proto) && action is { } added)
                ent.Comp.ActionEntities.Add(added);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_shapeLost.Count > 0)
        {
            foreach (var body in _shapeLost.ToArray())
            {
                _collapse.TryCollapse(body);
            }

            _shapeLost.Clear();
        }

        foreach (var uid in _givenAway.ToArray())
        {
            if (!TerminatingOrDeleted(uid))
                _projector.TryReveal(uid);
        }

        var now = _timing.CurTime;
        var broken = new List<EntityUid>();
        var mimics = EntityQueryEnumerator<WGProteanMimicComponent>();
        while (mimics.MoveNext(out var uid, out _))
        {
            if (!HasComp<ChameleonDisguisedComponent>(uid))
                broken.Add(uid);
        }

        foreach (var uid in broken)
        {
            Broken(uid, _givenAway.Contains(uid) ? "wg-protean-mimic-break-given-away" : "wg-protean-mimic-break-self");
        }

        _givenAway.Clear();
        if (now < _nextUpkeep)
            return;

        _nextUpkeep = now + UpkeepInterval;
        var thin = new List<Entity<WGProteanFormComponent>>();
        var forms = EntityQueryEnumerator<WGProteanFormComponent>();
        while (forms.MoveNext(out var uid, out var form))
        {
            if (!TryComp(form.Body, out WGNanomassComponent? nanomass))
                continue;

            var upkeep = nanomass.Upkeep * (float) UpkeepInterval.TotalSeconds;
            _nanomass.SpendMass(form.Body, form.Pooled ? upkeep / nanomass.PooledUpkeepDivisor : upkeep);
            if (_nanomass.GetMass(form.Body) < nanomass.ThinThreshold)
                thin.Add((uid, form));
        }

        foreach (var form in thin)
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-mass-starving"), form, form, PopupType.MediumCaution);
            Gather(form);
        }
    }

    /// <summary>Why the Protean can't change shape now, or null when it can.</summary>
    private LocId? ChangeRefusal(Entity<WGProteanFormsComponent> ent)
    {
        if (HasComp<WGProteanWornComponent>(ent))
            return "wg-protean-shift-worn";

        if (HasComp<WGProteanDormantComponent>(ent))
            return "wg-protean-shift-busy";

        // A rider in the harness would be left inside a paused body or a disguise.
        if (HasComp<WGProteanHostComponent>(ent))
            return "wg-protean-stack-carrying";

        if (_harness.GetHarness(ent) is { } harness
            && (harness.Comp2.State != ModSuitState.Inactive || _modSuit.GetDeployedParts((harness.Owner, harness.Comp2)).Any()))
            return "wg-protean-shift-busy";

        return _nanomass.GetMass(ent) < ent.Comp.ChangeCost ? "wg-protean-not-enough" : null;
    }

    private bool TryPay(Entity<WGProteanFormsComponent> ent)
    {
        if (ChangeRefusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _nanomass.SpendMass(ent.Owner, ent.Comp.ChangeCost);
        return true;
    }

    /// <summary>A worn Protean can't change shape, and is told so before anything else gets in the way.</summary>
    private bool RefusedWorn(EntityUid uid)
    {
        if (!HasComp<WGProteanWornComponent>(uid))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-shift-worn"), uid, uid);
        return true;
    }

    /// <summary>Gives back what <see cref="TryPay"/> took, for a change that failed anyway.</summary>
    private void Refund(Entity<WGProteanFormsComponent> ent)
    {
        _nanomass.SetMass(ent.Owner, _nanomass.GetMass(ent) + ent.Comp.ChangeCost);
    }

    /// <summary>The checks <see cref="PolymorphSystem.PolymorphEntity(EntityUid, PolymorphConfiguration)"/> makes, so a polymorph that would fail costs nothing.</summary>
    private bool CanPolymorph(EntityUid uid, PolymorphConfiguration config)
    {
        if (!config.AllowRepeatedMorphs && HasComp<PolymorphedEntityComponent>(uid))
            return false;

        if (TryComp(uid, out PolymorphableComponent? polymorphable)
            && polymorphable.LastPolymorphEnd is { } end
            && _timing.CurTime < end + config.Cooldown)
            return false;

        if (!TryComp(uid, out MobStateComponent? mob))
            return false;

        return config.PolymorphTheLiving && _mobState.IsAlive(uid, mob)
            || config.PolymorphTheCritical && _mobState.IsIncapacitated(uid, mob)
            || config.PolymorphTheDead && _mobState.IsDead(uid, mob);
    }

    /// <summary>
    /// Whatever is held stays where the Protean was, and so does all it carries but a few small things: in the harness, in
    /// anything else it wears that stores things, in its pockets, on its belt and slung on its suit.
    /// </summary>
    public int LeaveBehind(Entity<WGProteanFormsComponent> ent)
    {
        var count = 0;
        foreach (var held in _hands.EnumerateHeld(ent).ToArray())
        {
            if (_hands.TryDrop(ent.Owner, held, checkActionBlocker: false))
                count++;
        }

        // The smallest go first, so as much as possible goes along.
        var room = ent.Comp.CarryCells;
        var limit = _items.GetItemSizeWeight(ent.Comp.CarrySize);
        foreach (var (item, cells) in Carried(ent).OrderBy(c => c.Cells).ToArray())
        {
            if (cells <= room && _items.GetItemSizeWeight(Comp<ItemComponent>(item).Size) <= limit)
            {
                room -= cells;
                continue;
            }

            if (!_container.TryGetContainingContainer(item, out var holder) || !_container.Remove(item, holder))
                continue;

            _transform.DropNextTo(item, ent.Owner);
            count++;
        }

        if (count > 0)
            _popup.PopupEntity(Loc.GetString("wg-protean-left-behind", ("count", count)), ent, ent);
        return count;
    }

    /// <summary>What a Protean carries rather than wears, with the storage cells each thing fills.</summary>
    private IEnumerable<(EntityUid Item, int Cells)> Carried(EntityUid protean)
    {
        if (!_inventory.TryGetSlots(protean, out var slots))
            yield break;

        foreach (var slot in slots)
        {
            if (!_inventory.TryGetSlotEntity(protean, slot.Name, out var worn))
                continue;

            var items = (slot.SlotFlags & CarryingSlots) != 0 ? new[] { worn.Value }
                : TryComp(worn, out StorageComponent? storage) ? storage.Container.ContainedEntities
                : (IReadOnlyList<EntityUid>) Array.Empty<EntityUid>();
            foreach (var item in items)
            {
                if (TryComp(item, out ItemComponent? comp))
                    yield return (item, _items.GetItemShape(comp).GetArea());
            }
        }
    }

    private void OnPuddleAction(Entity<WGProteanFormsComponent> ent, ref WGProteanPuddleActionEvent args)
    {
        args.Handled = true;
        TryPuddle(ent);
    }

    /// <summary>Lets go of the body's shape and lies as a puddle of the look the player picked.</summary>
    public EntityUid? TryPuddle(Entity<WGProteanFormsComponent> ent)
    {
        var look = CompOrNull<WGProteanComponent>(ent)?.Puddle ?? WGProteanPuddle.Slime;
        if (!ent.Comp.Puddles.TryGetValue(look, out var polymorph))
            return null;

        var name = Identity.Entity(ent, EntityManager);
        var puddle = Change(ent, polymorph, true);
        if (puddle != null)
            _popup.PopupEntity(Loc.GetString("wg-protean-pool-others", ("name", name)), puddle.Value, Filter.PvsExcept(puddle.Value), true);
        return puddle;
    }

    private EntityUid? Change(Entity<WGProteanFormsComponent> ent, ProtoId<PolymorphPrototype> polymorph, bool pooled)
    {
        var config = _proto.Index(polymorph).Configuration;
        if (!CanPolymorph(ent, config))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-shift-busy"), ent, ent);
            return null;
        }

        if (!TryPay(ent))
            return null;

        LeaveBehind(ent);
        if (_polymorph.PolymorphEntity(ent, config) is not { } shape)
        {
            Refund(ent);
            return null;
        }

        var form = EnsureComp<WGProteanFormComponent>(shape);
        form.Body = ent;
        form.Pooled = pooled;
        CarryInto(ent, (shape, form));
        if (pooled)
            _look.Paint(shape, ent);
        if (!pooled)
            DropAnimalNeeds(shape);

        AddWayBack((shape, form), pooled ? PuddleAction : AnimalAction);
        EntityUid? seep = null;
        if (pooled && _actions.AddAction(shape, ref seep, SeepAction))
            form.ActionEntities.Add(seep.Value);

        _sounds.Play(shape, pooled ? WGProteanSound.Puddle : WGProteanSound.Shape);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} became {ToPrettyString(shape):shape}");
        return shape;
    }

    /// <summary>Puts the button that made the shape on it, lit, to change back with; a shape has no hands to be free.</summary>
    private void AddWayBack(Entity<WGProteanFormComponent> shape, EntProtoId proto)
    {
        EntityUid? action = null;
        if (!_actions.AddAction(shape, ref action, out var data, proto))
            return;

        data.CheckCanInteract = false;
        Dirty(action.Value, data);
        _actions.SetToggled(action, true);
        _meta.SetEntityDescription(action.Value, Loc.GetString("wg-protean-cohere-desc"));
        shape.Comp.ActionEntities.Add(action.Value);
    }

    /// <summary>
    /// What an animal feels and a Protean doesn't: breath, hunger, thirst, thin air and cold. Heat and high pressure
    /// still reach it.
    /// </summary>
    private void DropAnimalNeeds(EntityUid animal)
    {
        RemComp<RespiratorComponent>(animal);
        RemComp<HungerComponent>(animal);
        RemComp<ThirstComponent>(animal);

        // Without slots to cover, nothing it wears works these out again.
        if (TryComp(animal, out BarotraumaComponent? barotrauma))
        {
            barotrauma.ProtectionSlots = new List<string>();
            barotrauma.LowPressureMultiplier = NoLowPressure;
        }

        if (TryComp(animal, out TemperatureComponent? temperature))
            temperature.ColdDamageThreshold = NoCold;
    }

    /// <summary>The damage that collapses the body, and the damage that takes the shape down; they count as equal.</summary>
    private bool TryGetLimits(EntityUid body, EntityUid shape, out FixedPoint2 bodyLimit, out FixedPoint2 shapeLimit)
    {
        bodyLimit = shapeLimit = FixedPoint2.Zero;
        if (!_mobThreshold.TryGetIncapThreshold(body, out var first) || !_mobThreshold.TryGetIncapThreshold(shape, out var second)
            || first <= 0 || second <= 0)
            return false;

        bodyLimit = first.Value;
        shapeLimit = second.Value;
        return true;
    }

    /// <summary>Gives a fresh shape the same share of its health lost as the body has.</summary>
    private void CarryInto(EntityUid body, Entity<WGProteanFormComponent> shape)
    {
        if (!TryComp(body, out DamageableComponent? from) || !TryComp(shape, out DamageableComponent? to)
            || !TryGetLimits(body, shape, out var bodyLimit, out var shapeLimit))
            return;

        // Rounded down, so a shape taken to its limit always takes the body to its own.
        var damage = new DamageSpecifier(to.Damage);
        foreach (var (type, amount) in from.Damage.DamageDict)
        {
            damage.DamageDict[type] = FixedPoint2.FromCents((int) Math.Floor(amount.Value * shapeLimit.Double() / bodyLimit.Double()));
        }

        shape.Comp.Start = new DamageSpecifier(damage);
        _damageable.SetDamage(shape, to, damage);
    }

    private void OnFormReverted(Entity<WGProteanFormComponent> ent, ref PolymorphedEvent args)
    {
        if (args.IsRevert)
            CarryBack(ent, args.NewEntity);
    }

    /// <summary>
    /// Adds what the shape took, or healed, to the damage the body went in with, by the same share. Changing back and
    /// forth alone changes nothing. It stops at the body's limit: that collapses it, and past it lies dead.
    /// </summary>
    private void CarryBack(Entity<WGProteanFormComponent> shape, EntityUid body)
    {
        if (!TryComp(shape, out DamageableComponent? from) || !TryComp(body, out DamageableComponent? to)
            || !TryGetLimits(body, shape, out var bodyLimit, out var shapeLimit))
            return;

        var damage = new DamageSpecifier(to.Damage);
        foreach (var (type, amount) in from.Damage.DamageDict)
        {
            var change = amount - shape.Comp.Start.DamageDict.GetValueOrDefault(type);
            if (change == FixedPoint2.Zero)
                continue;

            var carried = damage.DamageDict.GetValueOrDefault(type) + RoundedUp(change, bodyLimit, shapeLimit);
            damage.DamageDict[type] = FixedPoint2.Max(carried, FixedPoint2.Zero);
        }

        var total = damage.GetTotal();
        if (total > bodyLimit)
        {
            foreach (var (type, amount) in damage.DamageDict.ToArray())
            {
                damage.DamageDict[type] = RoundedUp(amount, bodyLimit, total);
            }
        }

        _damageable.SetDamage(body, to, damage);
    }

    /// <summary>The amount times one limit over another, with any fraction of a hundredth counted against the Protean.</summary>
    private static FixedPoint2 RoundedUp(FixedPoint2 amount, FixedPoint2 over, FixedPoint2 under)
    {
        return FixedPoint2.FromCents((int) Math.Ceiling(amount.Value * over.Double() / under.Double()));
    }

    private void OnPuddleAgain(Entity<WGProteanFormComponent> ent, ref WGProteanPuddleActionEvent args)
    {
        args.Handled = true;
        Gather(ent);
    }

    private void OnAnimalAgain(Entity<WGProteanFormComponent> ent, ref WGProteanMimicAnimalActionEvent args)
    {
        args.Handled = true;
        Gather(ent);
    }

    /// <summary>Climbs back into the body.</summary>
    public EntityUid? Gather(Entity<WGProteanFormComponent> ent)
    {
        var at = _transform.GetMoverCoordinates(ent);
        if (_polymorph.Revert(ent.Owner) is not { } body)
            return null;

        _popup.PopupCoordinates(Loc.GetString("wg-protean-cohere-others"), at, Filter.PvsExcept(body), true);
        _sounds.Play(at, WGProteanSound.Gather);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(body):player} gathered back into its body");
        return body;
    }

    /// <summary>
    /// A shape that is eaten, recycled or deleted would leave the body paused forever. It comes back where the shape
    /// was, with the mind, and collapses next update: losing the shape is as bad as losing the body.
    /// </summary>
    private void OnFormTerminating(Entity<WGProteanFormComponent> ent, ref EntityTerminatingEvent args)
    {
        var body = ent.Comp.Body;
        var xform = Transform(ent);

        // A body no longer on the paused map was already reverted; a shape going with its map or grid has nowhere to put it.
        if (TerminatingOrDeleted(body)
            || _polymorph.PausedMap is not { } paused
            || Transform(body).MapUid != paused
            || xform.MapUid is not { } map
            || TerminatingOrDeleted(map))
            return;

        var at = _transform.GetMapCoordinates(ent, xform);
        var coords = xform.GridUid is { } grid && !TerminatingOrDeleted(grid)
            ? _transform.ToCoordinates(grid, at)
            : _transform.ToCoordinates(map, at);
        _transform.SetCoordinates(body, coords);

        if (_mind.TryGetMind(ent, out var mindId, out var mind))
            _mind.TransferTo(mindId, body, mind: mind);

        var ev = new PolymorphedEvent(ent, body, true);
        RaiseLocalEvent(ent, ref ev);

        _shapeLost.Add(body);
        _adminLog.Add(LogType.WGProtean, LogImpact.High, $"{ToPrettyString(body):player} lost its shape {ToPrettyString(ent.Owner):shape} and came back at {coords:coordinates}");
    }

    private void OnMimicObject(Entity<WGProteanFormsComponent> ent, ref WGProteanMimicObjectActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryMimic(ent, args.Target);
    }

    /// <summary>Copies an object it can see; never a person. Everything is checked before it pays, so a refused copy is free.</summary>
    public bool TryMimic(Entity<WGProteanFormsComponent> ent, EntityUid target)
    {
        if (RefusedWorn(ent))
            return false;

        if (HasComp<HumanoidAppearanceComponent>(target) || HasComp<MindContainerComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-mimic-person"), ent, ent);
            return false;
        }

        // The projector refuses these itself, but only after the price would be paid.
        if (_container.IsEntityInContainer(ent) || _container.IsEntityInContainer(target))
        {
            _popup.PopupEntity(Loc.GetString("chameleon-projector-inside-container"), ent, ent);
            return false;
        }

        if (EnsureProjector(ent) is not { } projector)
            return false;

        if (_projector.IsInvalid(projector.Comp, target))
        {
            _popup.PopupEntity(Loc.GetString("chameleon-projector-invalid"), ent, ent);
            return false;
        }

        if (!TryPay(ent))
            return false;

        LeaveBehind(ent);
        if (!_projector.TryDisguise(projector, ent, target))
        {
            Refund(ent);
            return false;
        }

        EnsureComp<WGProteanMimicComponent>(ent);
        _sounds.Play(ent, WGProteanSound.Shape);
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} copied {ToPrettyString(target):target}");
        return true;
    }

    /// <summary>
    /// The hidden projector kept inside the Protean. A disguise strips the actions its projector provided when it
    /// ends, so the Protean can't be its own projector without losing every action it gave itself.
    /// </summary>
    public Entity<ChameleonProjectorComponent>? EnsureProjector(Entity<WGProteanFormsComponent> ent)
    {
        var slot = _container.EnsureContainer<Robust.Shared.Containers.ContainerSlot>(ent, WGProteanFormsComponent.MimicContainer);
        if (slot.ContainedEntity is { } existing)
            return TryComp(existing, out ChameleonProjectorComponent? existingComp) ? (existing, existingComp) : null;

        if (!TrySpawnInContainer(ent.Comp.MimicProjector, ent, WGProteanFormsComponent.MimicContainer, out var spawned)
            || !TryComp(spawned, out ChameleonProjectorComponent? projector))
            return null;

        return (spawned.Value, projector);
    }

    private void OnMimicHurt(Entity<WGProteanMimicComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            _givenAway.Add(ent);
    }

    private void OnMimicAttack(Entity<WGProteanMimicComponent> ent, ref MeleeAttackEvent args)
    {
        _givenAway.Add(ent);
    }

    private void OnMimicShoot(Entity<WGProteanMimicComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        if (!args.Cancelled)
            _givenAway.Add(ent);
    }

    private void OnMimicThrow(Entity<WGProteanMimicComponent> ent, ref BeforeThrowEvent args)
    {
        if (!args.Cancelled)
            _givenAway.Add(ent);
    }

    /// <summary>A touch, a hit, or a blow, shot or throw of its own broke the copy: the Protean stands up, staggered.</summary>
    private void Broken(EntityUid uid, LocId why)
    {
        RemComp<WGProteanMimicComponent>(uid);
        if (!TryComp(uid, out WGProteanFormsComponent? forms))
            return;

        _stun.TryKnockdown(uid, forms.MimicStagger, true);
        _popup.PopupEntity(Loc.GetString(why), uid, uid, PopupType.MediumCaution);
        _sounds.Play(uid, WGProteanSound.MimicBreak);
        _popup.PopupEntity(Loc.GetString("wg-protean-mimic-break-others", ("thing", Loc.GetString("wg-protean-mimic-thing")), ("name", Identity.Entity(uid, EntityManager))),
            uid, Filter.PvsExcept(uid), true);
    }

    /// <summary>Up close, a copied object's surface crawls.</summary>
    private void OnDisguiseExamined(Entity<ChameleonDisguiseComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && HasComp<WGProteanComponent>(ent.Comp.User))
            args.PushMarkup(Loc.GetString("wg-protean-mimic-tell"));
    }

    /// <summary>Opens the animals on the harness's radial menu.</summary>
    private void OnMimicAnimal(Entity<WGProteanFormsComponent> ent, ref WGProteanMimicAnimalActionEvent args)
    {
        if (args.Handled || RefusedWorn(ent) || _harness.GetHarness(ent) is not { } harness)
            return;

        args.Handled = true;
        var entries = ent.Comp.Animals.Keys.Select(mob => new RadialSelectorEntry { Prototype = mob }).ToList();
        _ui.SetUiState(harness.Owner, RadialSelectorUiKey.Key, new RadialSelectorState(entries, true));
        _ui.OpenUi(harness.Owner, RadialSelectorUiKey.Key, ent);
    }

    /// <summary>Takes the picked animal's shape, if it was one of the animals; false when the pick was something else.</summary>
    public bool TrySelectAnimal(EntityUid protean, string picked)
    {
        if (!TryComp(protean, out WGProteanFormsComponent? forms)
            || !forms.Animals.TryGetValue(picked, out var polymorph))
            return false;

        Change((protean, forms), polymorph, false);
        return true;
    }

    /// <summary>Starts threading a puddle under an adjacent door.</summary>
    private void OnSeep(Entity<WGProteanFormComponent> ent, ref WGProteanSeepActionEvent args)
    {
        if (args.Handled || !ent.Comp.Pooled || !HasComp<DoorComponent>(args.Target))
            return;

        args.Handled = true;
        if (SeepRefusal(ent, args.Target, out _) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, SeepTime(ent, args.Target), new WGProteanSeepDoAfterEvent(), ent, target: args.Target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
            }))
            return;

        _popup.PopupEntity(Loc.GetString("wg-protean-seep-self"), ent, ent);
        _sounds.Play(ent, WGProteanSound.Seep);
        _popup.PopupEntity(Loc.GetString("wg-protean-seep-near"), ent, Filter.PvsExcept(ent), true);
        if (SeepRefusal(ent, args.Target, out var far) == null)
            _popup.PopupCoordinates(Loc.GetString("wg-protean-seep-far"), far, Filter.Pvs(far, entityMan: EntityManager).RemoveWhereAttachedEntity(e => e == ent.Owner), true);
    }

    /// <summary>How long getting under a door takes: longer if the Protean, going by the ID on its body, couldn't open it.</summary>
    public TimeSpan SeepTime(Entity<WGProteanFormComponent> ent, EntityUid door)
    {
        var body = ent.Comp.Body;
        if (!TryComp(body, out WGProteanFormsComponent? forms))
            return TimeSpan.FromSeconds(5);

        return (_doors.HasAccess(door, body) ? forms.SeepTime : forms.SeepTimeLocked) * _nanomass.ShiftSpeed(body);
    }

    /// <summary>A door made to hold someone: built as a brig or cell door, opened by brig access, or run by a timer.</summary>
    private bool HoldsPeople(EntityUid door, WGProteanFormsComponent forms)
    {
        if (Prototype(door)?.ID is { } id && forms.CellDoors.Contains(id))
            return true;

        if (_access.GetMainAccessReader(door, out var reader))
        {
            foreach (var list in reader.Value.Comp.AccessLists)
            {
                if (list.Contains(forms.CellAccess))
                    return true;
            }
        }

        if (!TryComp(door, out DeviceLinkSinkComponent? sink))
            return false;

        foreach (var source in sink.LinkedSources)
        {
            if (HasComp<SignalTimerComponent>(source))
                return true;
        }

        return false;
    }

    /// <summary>Why the puddle can't get under this door, or null with the tile it would come out on.</summary>
    public LocId? SeepRefusal(Entity<WGProteanFormComponent> ent, EntityUid door, out EntityCoordinates far)
    {
        far = default;
        if (TryComp(ent.Comp.Body, out WGProteanFormsComponent? forms) && HoldsPeople(door, forms))
            return "wg-protean-seep-cell";

        if (_weldable.IsWelded(door))
            return "wg-protean-seep-welded";

        var doorXform = Transform(door);
        if (doorXform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return "wg-protean-seep-blocked";

        var here = _maps.TileIndicesFor(grid, gridComp, Transform(ent).Coordinates);
        var through = _maps.TileIndicesFor(grid, gridComp, doorXform.Coordinates);
        var step = through - here;
        if (Math.Abs(step.X) + Math.Abs(step.Y) != 1)
            return "wg-protean-seep-blocked";

        var target = through + step;
        if (!_maps.TryGetTileRef(grid, gridComp, target, out var tile) || tile.Tile.IsEmpty
            || _turf.IsTileBlocked(grid, target, CollisionGroup.Impassable))
            return "wg-protean-seep-blocked";

        far = _maps.GridTileToLocal(grid, gridComp, target);
        return null;
    }

    private void OnSeeped(Entity<WGProteanFormComponent> ent, ref WGProteanSeepDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } door)
            return;

        args.Handled = true;
        FinishSeep(ent, door);
    }

    /// <summary>Puts the puddle on the far side of the door, which never opens.</summary>
    public bool FinishSeep(Entity<WGProteanFormComponent> ent, EntityUid door)
    {
        if (SeepRefusal(ent, door, out var far) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _transform.SetCoordinates(ent, far);
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} seeped under {ToPrettyString(door):door}");
        return true;
    }
}
